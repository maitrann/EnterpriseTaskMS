using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P2-04 commit 2: committed notification rows reach only their owner's hub connection.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class NotificationRealtimeTests(PostgresFixture postgres)
{
    private static readonly Guid Task = TestDatabase.TaskId;

    private static HubConnection Connect(ApiFactory factory, Guid user, ConcurrentQueue<Guid> inbox, string role = "employee")
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri("https://localhost/hubs/notifications"), options =>
            {
                options.Transports = HttpTransportType.LongPolling; // TestServer has no real sockets
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => System.Threading.Tasks.Task.FromResult<string?>(ApiFactory.Token(user, role));
            })
            .Build();
        connection.On<NotificationEvent>("NotificationCreated", e => inbox.Enqueue(e.Id));
        return connection;
    }

    private sealed record NotificationEvent(Guid Id);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (await condition()) return;
            await System.Threading.Tasks.Task.Delay(100);
        }
        Assert.Fail("Condition was not met in time.");
    }

    [PostgresFact]
    public async Task CommittedNotificationsArePushedOnlyToTheirOwner_AndAnonymousCannotConnect()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            UPDATE tasks SET is_confidential = false;
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{Task}}', '{{TestDatabase.Employee}}', 'co_assignee');
            DELETE FROM notifications;
            """);
        await using var factory = new ApiFactory(db, realtime: true);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var anonymous = factory.CreateApiClient();

        // Negative: no token, no hub.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", null)).StatusCode);

        // The listener holds its own session with LISTEN.
        await WaitUntilAsync(async () => await db.ScalarAsync<long>(
            "SELECT count(*) FROM pg_stat_activity WHERE application_name = 'etms-notification-listener' AND query ILIKE 'LISTEN%';") > 0,
            TimeSpan.FromSeconds(20));

        var ownerInbox = new ConcurrentQueue<Guid>();
        var employeeInbox = new ConcurrentQueue<Guid>();
        await using var owner = Connect(factory, TestDatabase.Owner, ownerInbox);
        var boardSignals = 0;
        await using var bystander = Connect(factory, TestDatabase.Manager, new(), "manager");
        bystander.On("TasksChanged", () => { Interlocked.Increment(ref boardSignals); });
        await bystander.StartAsync();
        await using var employee = Connect(factory, TestDatabase.Employee, employeeInbox);
        await owner.StartAsync();
        await employee.StartAsync();

        // Status change: both recipients get exactly their own row id.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/tasks/{Task}/status", new { statusId = 2 })).StatusCode);
        var ownerRow = await db.ScalarAsync<Guid>($"SELECT id FROM notifications WHERE user_id = '{TestDatabase.Owner}';");
        var employeeRow = await db.ScalarAsync<Guid>($"SELECT id FROM notifications WHERE user_id = '{TestDatabase.Employee}';");
        await WaitUntilAsync(() => System.Threading.Tasks.Task.FromResult(ownerInbox.Contains(ownerRow) && employeeInbox.Contains(employeeRow)), TimeSpan.FromSeconds(15));
        // P3-03: open boards hear that something changed, also people who are not on the task. It carries nothing else.
        await WaitUntilAsync(() => System.Threading.Tasks.Task.FromResult(Volatile.Read(ref boardSignals) > 0), TimeSpan.FromSeconds(15));
        Assert.DoesNotContain(employeeRow, ownerInbox);
        Assert.DoesNotContain(ownerRow, employeeInbox);

        // Internal note: only Owner (creator) is notified, so only Owner's connection hears it.
        var before = employeeInbox.Count;
        await admin.PostAsJsonAsync($"/api/tasks/{Task}/comments", new { content = "Nội bộ", isInternal = true });
        var internalRow = await db.ScalarAsync<Guid>($"SELECT id FROM notifications WHERE user_id = '{TestDatabase.Owner}' AND type = 'task_comment';");
        await WaitUntilAsync(() => System.Threading.Tasks.Task.FromResult(ownerInbox.Contains(internalRow)), TimeSpan.FromSeconds(15));
        await System.Threading.Tasks.Task.Delay(1000);
        Assert.Equal(before, employeeInbox.Count);

        // A rolled-back change sends nothing.
        await System.Threading.Tasks.Task.Delay(500);
        var ownerBefore = ownerInbox.Count;
        var signalsBefore = Volatile.Read(ref boardSignals);
        await db.ExecuteAsync($"BEGIN; UPDATE tasks SET status_id = 3 WHERE id = '{Task}'; ROLLBACK;");
        await System.Threading.Tasks.Task.Delay(1500);
        Assert.Equal(ownerBefore, ownerInbox.Count);
        Assert.Equal(signalsBefore, Volatile.Read(ref boardSignals));
    }

    [Fact]
    public void ListenerIgnoresMalformedPayloads()
    {
        Assert.False(EnterpriseTask.Api.Realtime.NotificationListener.TryParse("not json", out _, out _));
        Assert.False(EnterpriseTask.Api.Realtime.NotificationListener.TryParse("{\"userId\":\"x\",\"id\":\"y\"}", out _, out _));
        var user = Guid.NewGuid(); var id = Guid.NewGuid();
        Assert.True(EnterpriseTask.Api.Realtime.NotificationListener.TryParse($"{{\"userId\":\"{user}\",\"id\":\"{id}\"}}", out var u, out var i));
        Assert.Equal((user, id), (u, i));
    }
}

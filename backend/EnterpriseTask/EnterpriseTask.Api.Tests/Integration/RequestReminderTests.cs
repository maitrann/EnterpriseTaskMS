using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-01: reminders of inter-department requests. HR asks IT; the manager heads IT, the employee handles the request.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RequestReminderTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Deadline = DateTimeOffset.Parse("2030-03-15T17:00:00+07:00");

    private static async Task<(TestDatabase Db, ApiFactory Factory, Guid Id)> PrepareAsync(PostgresFixture postgres)
    {
        var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"UPDATE departments SET manager_id='{TestDatabase.Manager}' WHERE code='IT'");
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin", await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'"));
        var created = await admin.PostAsJsonAsync("/api/inter-department-requests",
            new { type = "it-support", title = "VPN bị ngắt", description = "Mô tả", targetDepartmentId = it, priority = "medium", dueDate = "2030-03-15" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        await db.ExecuteAsync($"UPDATE inter_department_requests SET owner_id='{TestDatabase.Employee}', status='processing'; DELETE FROM notifications;");
        return (db, factory, id);
    }

    private static async Task<int?> ScanAsync(ApiFactory factory, DateTimeOffset now)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDeadlineReminderService>().SendForRequestsAsync(now, default);
    }

    /// <summary>What was sent since the last call, as "person: type".</summary>
    private static Task<string> SentAsync(TestDatabase db) => db.ScalarAsync<string>($"""
        WITH fresh AS (UPDATE notifications SET is_read = true WHERE NOT is_read RETURNING user_id, type::text AS type)
        SELECT coalesce(string_agg(who || ': ' || type, '; ' ORDER BY who), '') FROM (SELECT type, CASE user_id WHEN '{TestDatabase.Employee}' THEN 'handler'
          WHEN '{TestDatabase.Manager}' THEN 'head' WHEN '{TestDatabase.Admin}' THEN 'requester' ELSE 'other' END AS who FROM fresh) named;
        """);

    [PostgresFact]
    public async Task WarnsBeforeTheDeadline_ThenReportsItOnce()
    {
        var (db, factory, _) = await PrepareAsync(postgres);
        await using var database = db; await using var api = factory;
        // The deadline is the end of the working day in Vietnam, whatever the time zone of the server.
        Assert.Equal(Deadline.UtcDateTime, await db.ScalarAsync<DateTime>("SELECT sla_due_at AT TIME ZONE 'UTC' FROM inter_department_requests"));

        Assert.Equal(0, await ScanAsync(factory, Deadline.AddHours(-6).AddMinutes(-1))); // it-support warns 6 hours ahead
        Assert.Equal(2, await ScanAsync(factory, Deadline.AddHours(-6)));
        Assert.Equal("handler: request_due_soon; head: request_due_soon", await SentAsync(db));
        Assert.Equal(0, await ScanAsync(factory, Deadline));

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ScanAsync(factory, Deadline.AddMinutes(1))));
        Assert.Equal(3, results.Sum());
        Assert.Equal("handler: request_overdue; head: request_overdue; requester: request_overdue", await SentAsync(db));
        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(5)));

        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("SET ROLE authenticated; SELECT public.emit_request_reminders(now());"));
        Assert.Equal("42501", denied.SqlState);
    }

    [PostgresFact]
    public async Task WarnsTheRequesterWhenItWaitsForThem_AndLeavesFinishedRequestsAlone()
    {
        var (db, factory, _) = await PrepareAsync(postgres);
        await using var database = db; await using var api = factory;
        foreach (var status in new[] { "done", "closed", "rejected" })
        {
            await db.ExecuteAsync($"UPDATE inter_department_requests SET status='{status}'; DELETE FROM notifications;");
            Assert.Equal((status, 0), (status, await ScanAsync(factory, Deadline.AddDays(1))));
        }
        await db.ExecuteAsync($"UPDATE inter_department_requests SET status='waiting-requester'; UPDATE profiles SET is_active=false WHERE id='{TestDatabase.Employee}'; DELETE FROM notifications;");
        await ScanAsync(factory, Deadline.AddHours(-1));
        Assert.Equal("head: request_due_soon; requester: request_due_soon", await SentAsync(db));

        // One person in two roles is told once; nobody handling it yet still reaches the head.
        await db.ExecuteAsync($"UPDATE inter_department_requests SET status='received', owner_id=NULL, requester_user_id='{TestDatabase.Manager}'; DELETE FROM notifications;");
        Assert.Equal(1, await ScanAsync(factory, Deadline.AddHours(1)));
    }

    [PostgresFact]
    public async Task TheNotificationLeadsToTheRequest_ForThoseWhoMayOpenIt()
    {
        var (db, factory, id) = await PrepareAsync(postgres);
        await using var database = db; await using var api = factory;
        await ScanAsync(factory, Deadline.AddHours(-1));
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee", await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"));
        var note = Assert.Single(JsonDocument.Parse(await employee.GetStringAsync("/api/notifications")).RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(id, note.GetProperty("requestId").GetGuid());
        Assert.Equal("VPN bị ngắt", JsonDocument.Parse(await employee.GetStringAsync($"/api/inter-department-requests/{id}")).RootElement.GetProperty("title").GetString());

        await db.ExecuteAsync("UPDATE inter_department_requests SET owner_id=NULL, target_department_id=(SELECT id FROM departments WHERE code='ACC')");
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync($"/api/inter-department-requests/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync($"/api/inter-department-requests/{Guid.NewGuid()}")).StatusCode);
    }
}

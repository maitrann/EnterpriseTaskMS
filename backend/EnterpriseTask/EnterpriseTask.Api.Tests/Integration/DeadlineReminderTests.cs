using EnterpriseTask.Api.Services;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-01: who is reminded, on which day, and never twice.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DeadlineReminderTests(PostgresFixture postgres)
{
    private static readonly DateOnly Deadline = new(2026, 10, 16);

    /// <summary>Given by Owner to Employee, with Manager helping and Admin watching.</summary>
    private static async Task<TestDatabase> PrepareAsync(PostgresFixture postgres, DateOnly deadline)
    {
        var db = await postgres.CreateDatabaseAsync();
        await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            UPDATE tasks SET due_date = '{{deadline:yyyy-MM-dd}}';
            DELETE FROM task_assignments;
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{TestDatabase.TaskId}}', '{{TestDatabase.Employee}}', 'assignee'),
              ('{{TestDatabase.TaskId}}', '{{TestDatabase.Manager}}', 'co_assignee'), ('{{TestDatabase.TaskId}}', '{{TestDatabase.Admin}}', 'watcher');
            DELETE FROM notifications;
            """);
        return db;
    }

    private static async Task<int?> ScanAsync(ApiFactory factory, DateOnly today)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDeadlineReminderService>().SendAsync(today, 3, default);
    }

    /// <summary>Everything sent so far as "Role: title", then cleared from view but kept for deduplication.</summary>
    private static Task<string> SentAsync(TestDatabase db) => db.ScalarAsync<string>($$"""
        WITH fresh AS (UPDATE notifications SET is_read = true WHERE NOT is_read RETURNING user_id, title)
        SELECT coalesce(string_agg(CASE user_id WHEN '{{TestDatabase.Employee}}' THEN 'assignee' WHEN '{{TestDatabase.Manager}}' THEN 'helper'
          WHEN '{{TestDatabase.Owner}}' THEN 'giver' ELSE 'other' END || ': ' || title, '; ' ORDER BY user_id), '') FROM fresh;
        """);

    [PostgresFact]
    public async Task EachStageRemindsTheRightPeopleOnce_AndAnExtendedDeadlineStartsAfresh()
    {
        await using var db = await PrepareAsync(postgres, Deadline);
        await using var factory = new ApiFactory(db);

        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(-4)));
        Assert.Equal(2, await ScanAsync(factory, Deadline.AddDays(-3)));
        Assert.Equal("assignee: Công việc còn 3 ngày là đến hạn; helper: Công việc còn 3 ngày là đến hạn", await SentAsync(db));
        // Later scans the same day and the days before the deadline stay silent.
        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(-3)));
        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(-1)));

        Assert.Equal(2, await ScanAsync(factory, Deadline));
        Assert.Equal("assignee: Công việc đến hạn hôm nay; helper: Công việc đến hạn hôm nay", await SentAsync(db));

        Assert.Equal(3, await ScanAsync(factory, Deadline.AddDays(1)));
        Assert.Equal("assignee: Công việc đã quá hạn; helper: Công việc đã quá hạn; giver: Công việc đã quá hạn", await SentAsync(db));
        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(2)));

        // More time was granted: the new deadline has its own reminders. Two days left still counts as "soon".
        await db.ExecuteAsync($"UPDATE tasks SET due_date = '{Deadline.AddDays(4):yyyy-MM-dd}'");
        Assert.Equal(2, await ScanAsync(factory, Deadline.AddDays(2)));
        Assert.Equal("assignee: Công việc còn 2 ngày là đến hạn; helper: Công việc còn 2 ngày là đến hạn", await SentAsync(db));
        // Someone who joins later is told once; the others are not told again.
        await db.ExecuteAsync($"INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{TestDatabase.TaskId}', '{TestDatabase.Owner}', 'co_assignee'); DELETE FROM notifications WHERE type = 'task_assigned';");
        Assert.Equal(1, await ScanAsync(factory, Deadline.AddDays(2)));
    }

    [PostgresFact]
    public async Task FinishedPausedArchivedTasksAndLockedAccountsAreLeftAlone()
    {
        await using var db = await PrepareAsync(postgres, Deadline);
        await using var factory = new ApiFactory(db);
        const string asAdmin = "SELECT set_config('request.jwt.claim.sub', '11111111-1111-1111-1111-111111111111', false);";
        foreach (var status in new[] { "completed", "closed", "cancelled", "on_hold" })
        {
            await db.ExecuteAsync($"{asAdmin} UPDATE tasks SET status_id = (SELECT id FROM task_statuses WHERE code = '{status}'), closed_at = NULL;");
            Assert.Equal((status, 0), (status, await ScanAsync(factory, Deadline.AddDays(1))));
        }
        await db.ExecuteAsync($"{asAdmin} UPDATE tasks SET status_id = 3, archived_at = now();");
        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(1)));
        await db.ExecuteAsync($"{asAdmin} UPDATE tasks SET archived_at = NULL, due_date = NULL;");
        Assert.Equal(0, await ScanAsync(factory, Deadline.AddDays(1)));
        await db.ExecuteAsync($"{asAdmin} UPDATE tasks SET due_date = '{Deadline:yyyy-MM-dd}'; UPDATE profiles SET is_active = false WHERE id = '{TestDatabase.Employee}'; DELETE FROM notifications;");
        Assert.Equal(2, await ScanAsync(factory, Deadline.AddDays(1)));
    }

    [PostgresFact]
    public async Task ConcurrentScansNeverRepeatAReminder_AndClientsCannotTriggerOne()
    {
        await using var db = await PrepareAsync(postgres, Deadline);
        await using var first = new ApiFactory(db);
        await using var second = new ApiFactory(db);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(n => ScanAsync(n % 2 == 0 ? first : second, Deadline)));
        Assert.Equal(2, results.Sum());
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM notifications"));

        // While one instance is scanning, another skips the round instead of waiting.
        await using (var holder = new NpgsqlConnection(db.ConnectionString))
        {
            await holder.OpenAsync();
            await using var transaction = await holder.BeginTransactionAsync();
            await using (var command = new NpgsqlCommand($"SELECT public.emit_deadline_reminders('{Deadline.AddDays(1):yyyy-MM-dd}', 3)", holder, transaction))
                Assert.Equal(3, await command.ExecuteScalarAsync());
            Assert.Null(await ScanAsync(first, Deadline.AddDays(1)));
            await transaction.RollbackAsync();
        }
        // That instance failed before committing, so the next round sends them.
        Assert.Equal(3, await ScanAsync(first, Deadline.AddDays(1)));

        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("SET ROLE authenticated; SELECT public.emit_deadline_reminders('2026-10-16', 3);"));
        Assert.Equal("42501", denied.SqlState);
    }

    [PostgresFact]
    public async Task InternalFunctionsAreClosedToClients_EvenWithSupabaseDefaultGrants()
    {
        await using var db = await PrepareAsync(postgres, Deadline);
        const string open = """
            SELECT count(*) FROM pg_proc p CROSS JOIN (VALUES ('anon'), ('authenticated')) client(name)
            WHERE p.proname IN ('emit_deadline_reminders', 'emit_notification', 'task_notification_recipients', 'write_audit',
              'can_access_task_as', 'can_view_task_internal_as', 'can_read_task_comment_as') AND has_function_privilege(client.name, p.oid, 'EXECUTE')
            """;
        await db.ExecuteAsync("""
            DO $$ BEGIN CREATE ROLE anon NOLOGIN; EXCEPTION WHEN duplicate_object THEN NULL; END $$;
            GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO anon, authenticated;
            """);
        Assert.Equal(14L, await db.ScalarAsync<long>(open));
        await db.ExecuteAsync(TestDatabase.ReadMigration("0011_deadline_reminders.sql"));
        Assert.Equal(0L, await db.ScalarAsync<long>(open));
    }

    [PostgresFact]
    public async Task TheBackgroundWorkerScansWhenTheApiStarts()
    {
        await using var db = await PrepareAsync(postgres, BusinessDate.Today().AddDays(-1));
        await using var factory = new ApiFactory(db, reminders: true);
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        for (var i = 0; i < 100 && await db.ScalarAsync<long>("SELECT count(*) FROM notifications") == 0; i++) await Task.Delay(100);
        var body = await employee.GetStringAsync("/api/notifications");
        Assert.Contains("task_overdue", body);
        Assert.Contains("TEST-1", body);
    }

    [Theory]
    [InlineData("2026-10-16T00:59:00Z", null)]         // 07:59 in Vietnam
    [InlineData("2026-10-16T01:00:00Z", "2026-10-16")] // 08:00
    [InlineData("2026-10-16T16:59:00Z", "2026-10-16")] // 23:59
    [InlineData("2026-10-16T17:30:00Z", null)]         // 00:30 the next day
    public void ScansFollowVietnamWorkingHours(string now, string? expected)
        => Assert.Equal(expected is null ? null : DateOnly.Parse(expected), DeadlineReminderWorker.ScanDay(DateTimeOffset.Parse(now), 8));
}

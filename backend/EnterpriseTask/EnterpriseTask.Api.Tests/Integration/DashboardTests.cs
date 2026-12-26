using System.Net;
using System.Text.Json;
using EnterpriseTask.Application.Common;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class BusinessDateTests
{
    [Theory]
    [InlineData("2026-12-26T16:59:59Z", "2026-12-26")]
    [InlineData("2026-12-26T17:00:00Z", "2026-12-27")]
    [InlineData("2026-12-26T00:30:00+07:00", "2026-12-26")]
    public void DayChangesAtMidnightInVietnam(string instant, string expected)
        => Assert.Equal(DateOnly.Parse(expected), BusinessDate.From(DateTimeOffset.Parse(instant)));
}

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DashboardTests(PostgresFixture postgres)
{
    // Department 1, relative to today: 30 on track, 4 overdue, 3 due soon, 2 completed late, 1 closed, 1 cancelled,
    // 1 without a deadline. Plus 1 archived overdue task and the confidential fixture task owned by Owner.
    private static async Task SeedAsync(TestDatabase db)
    {
        await TaskLifecycleTests.PrepareAsync(db);
        var today = BusinessDate.Today().ToString("yyyy-MM-dd");
        await db.ExecuteAsync($$"""
            UPDATE tasks SET due_date = '{{today}}'::date - 10 WHERE id = '{{TestDatabase.TaskId}}';
            INSERT INTO tasks(code,title,department_id,created_by,status_id,priority_id,due_date,archived_at)
            SELECT v.prefix || '-' || i, v.prefix || ' ' || i, 1, '{{TestDatabase.Admin}}',
              (SELECT id FROM task_statuses WHERE code::text = v.status), v.priority, '{{today}}'::date + v.due, CASE WHEN v.archived THEN now() END
            FROM (VALUES
              ('TRACK', 30, 'in_progress', 2,  20, FALSE),
              ('LATE',   3, 'in_progress', 1,  -1, FALSE),
              ('FLAG',   1, 'overdue',     4,   9, FALSE),
              ('TODAY',  1, 'assigned',    3,   0, FALSE),
              ('SOON',   2, 'assigned',    3,   2, FALSE),
              ('DONE',   2, 'completed',   4,  -5, FALSE),
              ('CLOSED', 1, 'closed',      4,  -5, FALSE),
              ('CANCEL', 1, 'cancelled',   4,  -5, FALSE),
              ('NODUE',  1, 'new',         2, NULL, FALSE),
              ('ARCH',   1, 'in_progress', 4,  -5, TRUE)
            ) v(prefix, amount, status, priority, due, archived), generate_series(1, v.amount) i;
            INSERT INTO task_assignments(task_id,user_id,assignment_type)
            SELECT id,'{{TestDatabase.Employee}}','assignee' FROM tasks WHERE code IN ('LATE-1','DONE-1');
            """);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static int[] Metrics(JsonElement summary)
        => new[] { "total", "open", "completed", "cancelled", "overdue", "dueSoon", "onTrack" }
            .Select(name => summary.GetProperty("tasks").GetProperty(name).GetInt32()).ToArray();

    [PostgresFact]
    public async Task SummaryCountsEveryReadableTask_AndFinishedTasksAreNeverOverdue()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await SeedAsync(db);
        await using var factory = new ApiFactory(db);

        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var summary = await GetAsync(admin, "/api/dashboard/summary");
        Assert.Equal([43, 39, 3, 1, 5, 3, 31], Metrics(summary));
        Assert.Equal(BusinessDate.Today().ToString("yyyy-MM-dd"), summary.GetProperty("today").GetString());

        // Overdue first, then priority: finished, cancelled and archived tasks never appear.
        var spotlight = summary.GetProperty("spotlight").EnumerateArray().ToArray();
        Assert.Equal(5, spotlight.Length);
        Assert.Equal("FLAG-1", spotlight[0].GetProperty("code").GetString());
        Assert.Equal("TEST-1", spotlight[1].GetProperty("code").GetString());
        Assert.All(spotlight, item => Assert.True(item.GetProperty("isOverdue").GetBoolean()));
    }

    [PostgresFact]
    public async Task SummaryIsScopedPerReader_AndDoesNotCountHiddenConfidentialTasks()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await SeedAsync(db);
        await using var factory = new ApiFactory(db);

        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var summary = await GetAsync(manager, "/api/dashboard/summary");
        Assert.Equal([42, 38, 3, 1, 4, 3, 31], Metrics(summary));
        Assert.DoesNotContain(summary.GetProperty("spotlight").EnumerateArray(), item => item.GetProperty("code").GetString() == "TEST-1");

        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        Assert.Equal([2, 1, 1, 0, 1, 0, 0], Metrics(await GetAsync(employee, "/api/dashboard/summary")));

        using var owner = factory.CreateApiClient(TestDatabase.Owner, "employee");
        Assert.Equal([1, 1, 0, 0, 1, 0, 0], Metrics(await GetAsync(owner, "/api/dashboard/summary")));

        using var anonymous = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/dashboard/summary")).StatusCode);
    }

    [PostgresFact]
    public async Task DepartmentCardsUseRealNumbers_ManagerAndConfidentialityRules()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await SeedAsync(db);
        await db.ExecuteAsync("INSERT INTO departments (company_id, code, name) VALUES (1, 'EMPTY', 'Phòng trống');");
        await using var factory = new ApiFactory(db);

        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var cards = (await GetAsync(admin, "/api/departments/cards")).EnumerateArray().ToArray();
        Assert.Equal(2, cards.Length);
        var busy = cards.Single(card => card.GetProperty("name").GetString() == "Phòng kiểm thử");
        Assert.Equal(39, busy.GetProperty("activeTasks").GetInt32());
        Assert.Equal(3, busy.GetProperty("completedTasks").GetInt32());
        Assert.Equal(5, busy.GetProperty("overdueTasks").GetInt32());
        Assert.Equal(87, busy.GetProperty("onTimeRate").GetInt32()); // 33 of 38 open tasks with a deadline
        Assert.Equal(4, busy.GetProperty("members").GetInt32());
        Assert.Equal("Chưa phân công", busy.GetProperty("lead").GetString());
        var empty = cards.Single(card => card.GetProperty("name").GetString() == "Phòng trống");
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("onTimeRate").ValueKind);
        Assert.False(busy.TryGetProperty("sla", out _));

        await db.ExecuteAsync($"UPDATE profiles SET full_name='Trưởng phòng' WHERE id='{TestDatabase.Manager}'; UPDATE departments SET manager_id='{TestDatabase.Manager}' WHERE id=1;");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var own = Assert.Single((await GetAsync(manager, "/api/departments/cards")).EnumerateArray());
        Assert.Equal("Trưởng phòng", own.GetProperty("lead").GetString());
        Assert.Equal(38, own.GetProperty("activeTasks").GetInt32());
        Assert.Equal(4, own.GetProperty("overdueTasks").GetInt32());
    }

    [PostgresFact]
    public async Task ProjectFiguresCoverEveryReadableTask_NotOnePage()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await SeedAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO projects(code,name,department_id,created_by,status) VALUES
              ('BIG','Big',1,'{{TestDatabase.Admin}}','active'), ('EMPTY','Empty',1,'{{TestDatabase.Admin}}','planning');
            UPDATE tasks SET project_id=(SELECT id FROM projects WHERE code='BIG'), progress=50
            WHERE code LIKE 'TRACK-%' OR code IN ('LATE-1','DONE-1','DONE-2','CANCEL-1','ARCH-1');
            -- A completed task counts as 100% even if its stored progress was never raised.
            UPDATE tasks SET progress=10 WHERE code='DONE-2';
            INSERT INTO tasks(code,title,department_id,created_by,status_id,priority_id,is_confidential,progress,project_id)
            VALUES ('SECRET','Secret',1,'{{TestDatabase.Owner}}',1,2,TRUE,0,(SELECT id FROM projects WHERE code='BIG'));
            """);
        await using var factory = new ApiFactory(db);
        static int?[] Figures(JsonElement page, string code)
        {
            var project = page.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("code").GetString() == code);
            return new[] { "taskCount", "activeTasks", "completedTasks", "overdueTasks", "progress" }
                .Select(name => project.GetProperty(name)).Select(v => v.ValueKind == JsonValueKind.Null ? (int?)null : v.GetInt32()).ToArray();
        }

        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var all = await GetAsync(admin, "/api/projects?pageSize=10");
        // 30 on track + 1 late + 2 done + 1 cancelled + 1 confidential; archived is left out. (31*50 + 2*100 + 0) / 34 = 51
        Assert.Equal([35, 32, 2, 1, 51], Figures(all, "BIG"));
        Assert.Equal([0, 0, 0, 0, null], Figures(all, "EMPTY"));

        // The employee may open the project (same department) but not the confidential task, so it is not counted.
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        var own = Figures(await GetAsync(employee, "/api/projects?pageSize=10"), "BIG");
        var listed = await GetAsync(employee, $"/api/tasks?pageSize=1&projectId={await db.ScalarAsync<Guid>("SELECT id FROM projects WHERE code='BIG'")}");
        Assert.Equal(listed.GetProperty("total").GetInt32(), own[0]);
        Assert.True(own[0] < 35);
    }
}

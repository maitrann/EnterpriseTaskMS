using System.Net;
using System.Text.Json;
using EnterpriseTask.Application.Common;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-10: rule-based advice never tells about work the reader may not open, and never changes anything.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskSuggestionTests(PostgresFixture postgres)
{
    private static readonly Guid It = RoleWalkthroughTests.ItTask;
    private static readonly Guid Hidden = Guid.Parse("b0000000-0000-0000-0000-000000000001");
    private static readonly string Today = BusinessDate.Today().ToString("yyyy-MM-dd");
    private static string Day(int days) => BusinessDate.Today().AddDays(days).ToString("yyyy-MM-dd");

    private static async Task<JsonElement> GetAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
    private static Dictionary<string, int?> Reasons(JsonElement of) => of.GetProperty("reasons").EnumerateArray()
        .ToDictionary(reason => reason.GetProperty("code").GetString()!, reason => reason.GetProperty("value").ValueKind == JsonValueKind.Null ? (int?)null : reason.GetProperty("value").GetInt32());
    private static JsonElement Person(JsonElement suggestions, Guid user) => suggestions.GetProperty("assignees").EnumerateArray().Single(item => item.GetProperty("userId").GetGuid() == user);

    /// <summary>Two confidential IT tasks of Owner that the IT manager may not open; the first is due after the visible IT task.</summary>
    private async Task<TestDatabase> PrepareAsync()
    {
        var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"""
            SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false);
            UPDATE tasks SET due_date='{Day(5)}', start_date='{Today}' WHERE id='{It}';
            INSERT INTO tasks(id,code,title,task_type,department_id,status_id,priority_id,created_by,reporter_id,start_date,due_date,is_confidential)
            SELECT v.id::uuid,v.code,'Việc mật','support',d.id,3,2,'{TestDatabase.Admin}','{TestDatabase.Admin}','{Day(-20)}',v.due::date,TRUE
            FROM departments d, (VALUES ('{Hidden}','CV-90','{Day(6)}'),('b0000000-0000-0000-0000-000000000002','CV-91','{Day(1)}')) v(id,code,due) WHERE d.code='IT';
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{TestDatabase.Owner}','assignee' FROM tasks WHERE is_confidential;
            """);
        return db;
    }

    [PostgresFact]
    public async Task AssigneeCounts_ComeOnlyFromVisibleWork_AndOnlyForWhoMayAssign()
    {
        await using var db = await PrepareAsync();
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        var hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        var path = $"/api/tasks/suggestions?departmentId={it}&taskType=support&dueDate={Day(5)}";

        // The manager is not told that somebody is busy with work they cannot see.
        var forManager = await GetAsync(manager, path);
        Assert.Equal(3, forManager.GetProperty("assignees").GetArrayLength());
        Assert.Equal(new() { ["openTasks"] = 0 }, Reasons(Person(forManager, TestDatabase.Owner)));
        Assert.DoesNotContain(forManager.GetProperty("assignees").EnumerateArray(), item => item.GetProperty("userId").GetGuid() == TestDatabase.Employee); // the busiest of four
        var forAdmin = await GetAsync(admin, $"{path}&excludeUserId={TestDatabase.Manager}");
        Assert.Equal(new() { ["openTasks"] = 2, ["dueAround"] = 1 }, Reasons(Person(forAdmin, TestDatabase.Owner)));
        Assert.DoesNotContain(forAdmin.GetProperty("assignees").EnumerateArray(), item => item.GetProperty("userId").GetGuid() == TestDatabase.Manager);

        // Accounting has no staff here; the employee of IT who works for it is offered.
        var accounting = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='ACC'");
        Assert.Equal(TestDatabase.Employee, Assert.Single((await GetAsync(manager, $"/api/tasks/suggestions?departmentId={accounting}")).GetProperty("assignees").EnumerateArray()).GetProperty("userId").GetGuid());

        // No right to assign, a department out of reach, or no department: no list at all.
        foreach (var (client, query) in new[] { (employee, path), (manager, $"/api/tasks/suggestions?departmentId={hr}"), (manager, "/api/tasks/suggestions") })
            Assert.Equal(JsonValueKind.Null, (await GetAsync(client, query)).GetProperty("assignees").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"{path}&taskId={Hidden}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/tasks/suggestions?dueDate=mai")).StatusCode);
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);

        // People who left are never suggested.
        await db.ExecuteAsync($"UPDATE profiles SET is_active=FALSE WHERE id='{TestDatabase.Owner}';");
        Assert.DoesNotContain((await GetAsync(manager, path)).GetProperty("assignees").EnumerateArray(), item => item.GetProperty("userId").GetGuid() == TestDatabase.Owner);
    }

    [PostgresFact]
    public async Task AssigneeHistory_CountsTheVietnameseDayOfFinishing_AndIgnoresTheTaskBeingEdited()
    {
        await using var db = await PrepareAsync();
        // Finished at 23:30 in Vietnam on the day it was due; the other two a day late. One of another type, one long ago.
        await db.ExecuteAsync($"""
            SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false);
            INSERT INTO tasks(code,title,task_type,department_id,status_id,priority_id,created_by,reporter_id,due_date,completed_at)
            SELECT 'H-'||v.n,'Việc cũ',v.type,d.id,5,2,'{TestDatabase.Manager}','{TestDatabase.Manager}','{Today}'::date-v.ago,('{Today}'::date-v.ago+v.late+time '23:30') AT TIME ZONE 'Asia/Ho_Chi_Minh'
            FROM departments d, (VALUES (1,'support',10,0),(2,'support',11,1),(3,'reporting',12,1),(4,'support',400,0)) v(n,type,ago,late) WHERE d.code='IT';
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{TestDatabase.Owner}','assignee' FROM tasks WHERE code LIKE 'H-%';
            """);
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var path = $"/api/tasks/suggestions?departmentId={await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'")}&taskType=support&dueDate={Day(5)}";

        var ranked = await GetAsync(manager, path);
        Assert.Equal(new() { ["openTasks"] = 0, ["sameTypeDone"] = 2, ["onTimeRate"] = 33 }, Reasons(Person(ranked, TestDatabase.Owner)));
        Assert.Equal(TestDatabase.Owner, ranked.GetProperty("assignees")[0].GetProperty("userId").GetGuid());

        await db.ExecuteAsync($"UPDATE profiles SET is_active=FALSE WHERE id IN ('{TestDatabase.Owner}','{RoleWalkthroughTests.Watcher}');");
        var before = Reasons(Person(await GetAsync(manager, path), TestDatabase.Employee))["openTasks"];
        Assert.Equal(before - 1, Reasons(Person(await GetAsync(manager, $"{path}&taskId={It}"), TestDatabase.Employee))["openTasks"]);
    }

    [PostgresFact]
    public async Task Risk_ExplainsItself_WithoutTheDeadlineOfHiddenWork()
    {
        await using var db = await PrepareAsync();
        await db.ExecuteAsync($"""
            SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false);
            INSERT INTO task_dependencies(task_id,depends_on_id,created_by) VALUES ('{It}','{Hidden}','{TestDatabase.Admin}');
            INSERT INTO task_extension_requests(task_id,requested_due_date,reason,status) VALUES ('{It}','{Day(5)}','Chờ hàng','approved'),('{It}','{Day(9)}','Chờ thêm','pending');
            """);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var watcher = factory.CreateApiClient(RoleWalkthroughTests.Watcher, "watcher");

        // That something hidden is open is already shown on the task; when it ends is not.
        foreach (var client in new[] { manager, watcher })
        {
            var risk = await GetAsync(client, $"/api/tasks/{It}/risk");
            Assert.Equal("medium", risk.GetProperty("level").GetString());
            Assert.Equal(new() { ["blocked"] = 1, ["extended"] = 1 }, Reasons(risk));
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/tasks/{Hidden}/risk")).StatusCode);
        }
        var full = await GetAsync(admin, $"/api/tasks/{It}/risk");
        Assert.Equal("high", full.GetProperty("level").GetString());
        Assert.Equal(1, Reasons(full)["blockedPastDeadline"]);

        var closed = await db.ScalarAsync<Guid>("SELECT id FROM tasks WHERE code='CV-3'");
        Assert.Equal("finished", (await GetAsync(manager, $"/api/tasks/{closed}/risk")).GetProperty("level").GetString());
        Assert.Equal(1, Reasons((await GetAsync(admin, $"/api/tasks/suggestions?taskId={Hidden}")).GetProperty("priority"))["waitingTasks"]);
    }

    [PostgresFact]
    public async Task AtRiskList_LeavesOutLateAndHiddenWork_AndReadingChangesNothing()
    {
        await using var db = await PrepareAsync();
        await db.ExecuteAsync($"""
            SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false);
            INSERT INTO tasks(code,title,department_id,status_id,priority_id,created_by,reporter_id,start_date,due_date,progress)
            SELECT v.code,v.code,d.id,v.status,2,'{TestDatabase.Manager}','{TestDatabase.Manager}','{Day(-20)}',v.due::date,v.progress
            FROM departments d, (VALUES ('LATE',3,'{Day(-1)}',0),('FAR',3,'{Day(20)}',50),('MEDIUM',3,'{Day(8)}',40),('HIGH',3,'{Day(9)}',0),('DONE',5,'{Day(1)}',0)) v(code,status,due,progress) WHERE d.code='IT';
            INSERT INTO task_assignments(task_id,user_id,assignment_type) SELECT id,'{TestDatabase.Employee}','assignee' FROM tasks WHERE code IN ('LATE','FAR','MEDIUM','DONE');
            """);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        const string state = "SELECT md5(string_agg(t::text, '|' ORDER BY t.id)) || (SELECT count(*) FROM audit_logs) || '-' || (SELECT count(*) FROM notifications) FROM tasks t";
        var before = await db.ScalarAsync<string>(state);

        var listed = (await GetAsync(manager, "/api/tasks/risks")).EnumerateArray().ToArray();
        Assert.Equal(["HIGH", "MEDIUM"], listed.Select(item => item.GetProperty("code").GetString()));
        Assert.Equal(["high", "medium"], listed.Select(item => item.GetProperty("level").GetString()));
        Assert.Equal(new() { ["behind"] = 68, ["unassigned"] = null }, Reasons(listed[0]));
        Assert.Equal("Nhân Viên Một", listed[1].GetProperty("assigneeName").GetString());
        Assert.Contains((await GetAsync(admin, "/api/tasks/risks")).EnumerateArray(), item => item.GetProperty("code").GetString() == "CV-91");

        await GetAsync(manager, $"/api/tasks/{It}/risk");
        await GetAsync(manager, $"/api/tasks/suggestions?taskId={It}&urgencyLevel=high");
        Assert.Equal(before, await db.ScalarAsync<string>(state));
    }
}

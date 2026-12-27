using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-05: saved filters, the "due" filter and column limits, with the production roles.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskBoardSettingsTests(PostgresFixture postgres)
{
    private static async Task<JsonElement> GetAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, string? name, object? filters) => client.PostAsJsonAsync("/api/task-board/views", new { name, filters });

    [PostgresFact]
    public async Task SavedViewsBelongToOnePerson_AndAcceptOnlyKnownFilters()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");

        var saved = JsonDocument.Parse(await (await SaveAsync(employee, " Việc trễ ", new { due = "overdue", tag = "Khách hàng" })).Content.ReadAsStringAsync()).RootElement.Clone();
        Assert.Equal("Việc trễ", saved.GetProperty("name").GetString());
        var id = saved.GetProperty("id").GetGuid();

        // The same name, however it is typed, replaces the view.
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(employee, "VIỆC TRỄ", new { due = "soon" })).StatusCode);
        var view = Assert.Single((await GetAsync(employee, "/api/task-board/views")).EnumerateArray());
        Assert.Equal((id, "soon", 1), (view.GetProperty("id").GetGuid(), view.GetProperty("filters").GetProperty("due").GetString(), view.GetProperty("filters").EnumerateObject().Count()));

        Assert.Empty((await GetAsync(manager, "/api/task-board/views")).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await manager.DeleteAsync($"/api/task-board/views/{id}")).StatusCode);

        foreach (var (name, filters) in new (string?, object?)[] { (" ", new { due = "soon" }), ("A", null), ("A", new { }), ("A", new { page = "2" }), ("A", new { due = "" }), ("A", new { search = new string('a', 201) }), (new string('a', 61), new { due = "soon" }) })
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(employee, name, filters)).StatusCode);

        for (var i = 2; i <= 20; i++) Assert.Equal(HttpStatusCode.OK, (await SaveAsync(employee, $"Bộ lọc {i}", new { due = "soon" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SaveAsync(employee, "Một bộ nữa", new { due = "soon" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(employee, "Bộ lọc 20", new { due = "overdue" })).StatusCode); // replacing still works
        Assert.Equal(HttpStatusCode.NoContent, (await employee.DeleteAsync($"/api/task-board/views/{id}")).StatusCode);
        Assert.Equal(19, (await GetAsync(employee, "/api/task-board/views")).GetArrayLength());

        using var anonymous = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/task-board/views")).StatusCode);
    }

    [PostgresFact]
    public async Task DueFilterUsesTheDashboardDefinitions()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"""
            INSERT INTO tasks(code,title,department_id,status_id,priority_id,created_by,reporter_id,due_date)
            SELECT v.code,v.code,(SELECT id FROM departments WHERE code='IT'),v.status,2,'{TestDatabase.Admin}','{TestDatabase.Admin}',(now() AT TIME ZONE 'Asia/Ho_Chi_Minh')::date+v.due
            FROM (VALUES ('LATE',3,-1),('FLAGGED',9,30),('TODAY',2,0),('SOON',2,2),('LATER',2,3),('DONE',5,-1)) v(code,status,due);
            """);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        async Task<string[]> CodesAsync(string due) => (await GetAsync(admin, $"/api/tasks?pageSize=100&due={due}")).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("code").GetString()!).Order().ToArray();

        Assert.Equal(["FLAGGED", "LATE"], await CodesAsync("overdue"));
        Assert.Equal(["SOON", "TODAY"], await CodesAsync("soon"));
        var summary = (await GetAsync(admin, "/api/dashboard/summary")).GetProperty("tasks");
        Assert.Equal((2, 2), (summary.GetProperty("overdue").GetInt32(), summary.GetProperty("dueSoon").GetInt32()));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/tasks?due=never")).StatusCode);
    }

    [PostgresFact]
    public async Task ColumnLimitsAreSetByWhoAssignsTheWork_AndCountOnlyVisibleTasks()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"""
            INSERT INTO tasks(code,title,department_id,status_id,priority_id,created_by,reporter_id,is_confidential)
            SELECT 'CV-90','Việc mật',id,3,2,'{TestDatabase.Admin}','{TestDatabase.Admin}',TRUE FROM departments WHERE code='IT';
            """);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        var hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        static async Task<HttpStatusCode> SetAsync(HttpClient client, long? department, long? status, int? max)
            => (await client.PutAsJsonAsync("/api/task-board/limits", new { departmentId = department, statusId = status, maxTasks = max })).StatusCode;
        async Task<(bool, int, int)[]> LimitsAsync(HttpClient client)
        {
            var body = await GetAsync(client, $"/api/task-board/limits?departmentId={it}");
            return body.GetProperty("limits").EnumerateArray().Select(item => (body.GetProperty("canEdit").GetBoolean(), item.GetProperty("maxTasks").GetInt32(), item.GetProperty("current").GetInt32())).ToArray();
        }

        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(manager, it, 3, 4));
        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(manager, it, 3, 1));
        Assert.Equal([(true, 1, 2)], await LimitsAsync(admin));
        Assert.Equal([(true, 1, 1)], await LimitsAsync(manager)); // the confidential task is not counted
        Assert.Equal([(false, 1, 1)], await LimitsAsync(employee));

        Assert.Equal(HttpStatusCode.Forbidden, await SetAsync(employee, it, 3, 9));
        Assert.Equal(HttpStatusCode.Forbidden, await SetAsync(manager, hr, 3, 9));
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/task-board/limits?departmentId={hr}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await SetAsync(admin, 999_999, 3, 9));
        foreach (var (department, status, max) in new (long?, long?, int?)[] { (it, 1, 5), (it, 5, 5), (it, null, 5), (null, 3, 5), (it, 3, 0), (it, 3, 501) })
            Assert.Equal(HttpStatusCode.BadRequest, await SetAsync(manager, department, status, max));

        // A limit warns; it never refuses the work.
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("/api/tasks", new { title = "Thêm việc", departmentId = it })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(manager, it, 3, null));
        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(manager, it, 3, null)); // nothing left to remove, nothing to log
        Assert.Empty(await LimitsAsync(manager));
        Assert.Equal(3L, await db.ScalarAsync<long>($"SELECT count(*) FROM audit_logs WHERE action='department.column_limit_changed' AND actor_id='{TestDatabase.Manager}' AND department_id={it}"));
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-04: dependencies between tasks and labels, with the production roles.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class PlanningToolsTests(PostgresFixture postgres)
{
    private static readonly Guid It = RoleWalkthroughTests.ItTask;
    private static readonly Guid Accounting = RoleWalkthroughTests.AccountingTask;
    private static readonly Guid Hidden = Guid.Parse("b0000000-0000-0000-0000-000000000001");

    private static async Task<JsonElement> GetAsync(HttpClient client, string path) => JsonDocument.Parse(await client.GetStringAsync(path)).RootElement.Clone();
    private static async Task<HttpStatusCode> LinkAsync(HttpClient client, Guid task, Guid dependsOn)
        => (await client.PostAsJsonAsync($"/api/tasks/{task}/dependencies", new { dependsOnId = dependsOn })).StatusCode;
    private static async Task<HttpStatusCode> FinishAsync(HttpClient client, Guid task)
        => (await client.PostAsJsonAsync($"/api/tasks/{task}/status", new { statusId = 5 })).StatusCode;

    [PostgresFact]
    public async Task LinkedWorkIsFinishedInOrder_WithoutCirclesOrNamingHiddenTasks()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"""
            INSERT INTO tasks(id,code,title,task_type,department_id,status_id,priority_id,created_by,reporter_id,due_date,is_confidential)
            SELECT '{Hidden}','CV-90','Phương án nhân sự mật','support',id,3,2,'{TestDatabase.Admin}','{TestDatabase.Admin}',current_date+5,TRUE FROM departments WHERE code='HR';
            """);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        using var watcher = factory.CreateApiClient(RoleWalkthroughTests.Watcher, "watcher");

        Assert.Equal(HttpStatusCode.NoContent, await LinkAsync(manager, It, Accounting));
        Assert.Equal(HttpStatusCode.NoContent, await LinkAsync(manager, It, Accounting)); // repeating it changes nothing
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM task_dependencies"));

        // Circles: itself, two tasks, three tasks.
        var third = JsonDocument.Parse(await (await manager.PostAsJsonAsync("/api/tasks", new { title = "Việc thứ ba" })).Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, await LinkAsync(manager, It, It));
        Assert.Equal(HttpStatusCode.Conflict, await LinkAsync(manager, Accounting, It));
        Assert.Equal(HttpStatusCode.NoContent, await LinkAsync(manager, Accounting, third));
        Assert.Equal(HttpStatusCode.Conflict, await LinkAsync(manager, third, It));
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/tasks/{Accounting}/dependencies/{third}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.DeleteAsync($"/api/tasks/{Accounting}/dependencies/{third}")).StatusCode);

        // Only who sets the deadline sets the order; nobody links to a task they cannot open.
        Assert.Equal(HttpStatusCode.Forbidden, await LinkAsync(employee, It, third));
        Assert.Equal(HttpStatusCode.Forbidden, await LinkAsync(watcher, It, Accounting));
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.DeleteAsync($"/api/tasks/{It}/dependencies/{Accounting}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync(manager, It, Hidden));
        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync(manager, It, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/tasks/{It}/dependencies", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await LinkAsync(admin, It, Hidden));

        // The hidden task is counted but never named, neither here nor in the history.
        var links = await GetAsync(employee, $"/api/tasks/{It}/dependencies");
        Assert.Equal("Việc phòng Kế toán", Assert.Single(links.GetProperty("waitsFor").EnumerateArray()).GetProperty("title").GetString());
        Assert.Equal((1, false), (links.GetProperty("hiddenUnfinished").GetInt32(), links.GetProperty("canChange").GetBoolean()));
        Assert.True((await GetAsync(manager, $"/api/tasks/{It}/dependencies")).GetProperty("canChange").GetBoolean());
        Assert.Equal(It, Assert.Single((await GetAsync(manager, $"/api/tasks/{Accounting}/dependencies")).GetProperty("blocks").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync($"/api/tasks/{Hidden}/dependencies")).StatusCode);
        var history = await employee.GetStringAsync($"/api/tasks/{It}/timeline");
        Assert.Contains("task.dependency_added", history);
        Assert.DoesNotContain("CV-90", history);
        var listed = (await GetAsync(employee, "/api/tasks?pageSize=100")).GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == It);
        Assert.Equal(2, listed.GetProperty("blockedByCount").GetInt32());

        // Neither the status command nor the edit form gets around the order.
        Assert.Equal(HttpStatusCode.Conflict, await FinishAsync(employee, It));
        var body = await GetAsync(manager, $"/api/tasks/{It}");
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PutAsJsonAsync($"/api/tasks/{It}", new
        {
            title = "Việc phòng CNTT", taskType = "support", projectId = body.GetProperty("projectId"), departmentId = body.GetProperty("departmentId"), statusId = 5, priorityId = 2,
            progress = 100, dueDate = body.GetProperty("dueDate").GetString(), assigneeId = body.GetProperty("assigneeId"), collaboratorIds = body.GetProperty("collaboratorIds"),
            watcherIds = body.GetProperty("watcherIds"), tags = Array.Empty<string>(), expectedRevision = body.GetProperty("revision")
        })).StatusCode);
        Assert.Equal(3L, await db.ScalarAsync<long>($"SELECT status_id FROM tasks WHERE id='{It}'"));

        // Finished one way or another (completed, cancelled), the predecessors let it go.
        await db.ExecuteAsync($"SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false); UPDATE tasks SET status_id=5 WHERE id='{Accounting}';");
        Assert.Equal(HttpStatusCode.Conflict, await FinishAsync(employee, It));
        await db.ExecuteAsync($"SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',false); UPDATE tasks SET status_id=8 WHERE id='{Hidden}';");
        Assert.Equal(HttpStatusCode.NoContent, await FinishAsync(employee, It));
        Assert.Equal(HttpStatusCode.Conflict, await LinkAsync(manager, It, third)); // too late to plan finished work
    }

    [PostgresFact]
    public async Task LabelsFilterTheList_AndOnlyLabelsOfVisibleWorkAreOffered()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync($"""
            INSERT INTO tasks(id,code,title,department_id,status_id,priority_id,created_by,reporter_id,is_confidential)
            SELECT '{Hidden}','CV-90','Việc mật',id,3,2,'{TestDatabase.Admin}','{TestDatabase.Admin}',TRUE FROM departments WHERE code='HR';
            INSERT INTO tags(name) VALUES ('Khách hàng'),('Sa thải');
            INSERT INTO task_tags(task_id,tag_id) SELECT '{It}'::uuid,id FROM tags WHERE name='Khách hàng' UNION ALL SELECT '{Hidden}'::uuid,id FROM tags;
            """);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        static string[] Tags(JsonElement options) => options.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString()!).ToArray();

        Assert.Equal(["Khách hàng"], Tags(await GetAsync(employee, "/api/tasks/form-options")));
        Assert.Equal(2, Tags(await GetAsync(admin, "/api/tasks/form-options")).Length);
        var filtered = await GetAsync(employee, "/api/tasks?tag=" + Uri.EscapeDataString("Khách hàng"));
        Assert.Equal(1, filtered.GetProperty("total").GetInt32());
        Assert.Equal(It, filtered.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(0, (await GetAsync(employee, "/api/tasks?tag=" + Uri.EscapeDataString("Sa thải"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await employee.GetAsync("/api/tasks?tag=" + new string('a', 121))).StatusCode);
    }
}
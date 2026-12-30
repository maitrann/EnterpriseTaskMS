using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>Creating and changing projects. The manager heads IT and also works with ACC; the seeded project belongs to HR.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ProjectManagementTests(PostgresFixture postgres)
{
    private static object Body(long department, string? code = null, string name = "Đổi máy chủ", string status = "active", Guid? owner = null, Guid[]? members = null, string? revision = null, string? end = "2030-06-30")
        => new { code, name, description = "Mô tả", departmentId = department, ownerId = owner, startDate = "2030-01-01", endDate = end, status, memberIds = members ?? [], expectedRevision = revision };

    private static async Task<JsonElement> FindAsync(HttpClient client, Guid id)
        => JsonDocument.Parse(await client.GetStringAsync("/api/projects?pageSize=100")).RootElement.GetProperty("items").EnumerateArray().SingleOrDefault(item => item.GetProperty("id").GetGuid() == id);

    private static async Task<Guid> SavedAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
    }

    private static async Task RefusedAsync(string reason, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("project:" + reason, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("type").GetString());
    }

    [PostgresFact]
    public async Task LeadersCreateInTheirDepartments_AndTheProjectLeadChangesIt()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        long it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'"), hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'"), acc = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='ACC'");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee", it);
        using var colleague = factory.CreateApiClient(TestDatabase.Owner, "employee", it);
        using var director = factory.CreateApiClient(RoleWalkthroughTests.Director, "director", hr);

        foreach (var (client, expected) in new[] { (manager, true), (director, true), (employee, false) })
            Assert.Equal(expected, JsonDocument.Parse(await client.GetStringAsync("/api/projects/permissions")).RootElement.GetProperty("canCreate").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync("/api/projects", Body(it))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/projects", Body(hr))).StatusCode);
        await SavedAsync(await manager.PostAsJsonAsync("/api/projects", Body(acc)));
        await SavedAsync(await director.PostAsJsonAsync("/api/projects", Body(it, "DA-MAY-CHU")));

        var id = await SavedAsync(await manager.PostAsJsonAsync("/api/projects", Body(it, owner: TestDatabase.Employee, members: [TestDatabase.Owner])));
        var project = await FindAsync(employee, id);
        Assert.Equal(("DA-002", "Nhân Viên Một", true), (project.GetProperty("code").GetString(), project.GetProperty("ownerName").GetString(), project.GetProperty("canEdit").GetBoolean()));
        Assert.Equal("Nhân Viên Hai", Assert.Single(project.GetProperty("members").EnumerateArray()).GetProperty("name").GetString());
        Assert.False((await FindAsync(colleague, id)).GetProperty("canEdit").GetBoolean());

        // The lead may change it, though not move it elsewhere. A member may only read.
        var revision = project.GetProperty("revision").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PutAsJsonAsync($"/api/projects/{id}", Body(it, revision: revision))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PutAsJsonAsync($"/api/projects/{id}", Body(acc, owner: TestDatabase.Employee, revision: revision))).StatusCode);
        await SavedAsync(await employee.PutAsJsonAsync($"/api/projects/{id}", Body(it, name: "Tên mới", owner: TestDatabase.Employee, revision: revision)));
        project = await FindAsync(manager, id);
        Assert.Equal(("DA-002", "Tên mới", 0), (project.GetProperty("code").GetString(), project.GetProperty("name").GetString(), project.GetProperty("members").GetArrayLength()));
        await RefusedAsync("Changed", await manager.PutAsJsonAsync($"/api/projects/{id}", Body(it, revision: revision)));
        Assert.Equal(HttpStatusCode.NotFound, (await manager.PutAsJsonAsync($"/api/projects/{Guid.NewGuid()}", Body(it))).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM audit_logs WHERE action='project.updated' AND entity_id='{id}' AND actor_id='{TestDatabase.Employee}' AND new_value->>'name'='Tên mới'"));
    }

    [PostgresFact]
    public async Task RefusesTakenCodes_PeopleWhoLeft_AndWrongDates()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        var id = await SavedAsync(await manager.PostAsJsonAsync("/api/projects", Body(it, "DA-WEB", members: [TestDatabase.Owner])));
        await RefusedAsync("CodeTaken", await manager.PostAsJsonAsync("/api/projects", Body(it, "da-web")));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/projects", Body(it, end: "2029-12-31"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/projects", Body(it, status: "deleted"))).StatusCode);

        // Someone who left stays on the project they were on, and cannot join another.
        await db.ExecuteAsync($"UPDATE profiles SET is_active=false WHERE id='{TestDatabase.Owner}'");
        await RefusedAsync("UnknownPerson", await manager.PostAsJsonAsync("/api/projects", Body(it, members: [TestDatabase.Owner])));
        var revision = (await FindAsync(manager, id)).GetProperty("revision").GetString();
        await SavedAsync(await manager.PutAsJsonAsync($"/api/projects/{id}", Body(it, "DA-WEB", members: [TestDatabase.Owner], revision: revision)));

        var codes = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => manager.PostAsJsonAsync("/api/projects", Body(it))));
        Assert.All(codes, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(6L, await db.ScalarAsync<long>("SELECT count(DISTINCT code) FROM projects WHERE code ~ '^DA-[0-9]+$'"));
    }

    [PostgresFact]
    public async Task EndsOnlyWithoutOpenTasks_ThenTakesNoNewWork()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager", it);
        var id = await SavedAsync(await manager.PostAsJsonAsync("/api/projects", Body(it)));
        object Task(string title) => new { title, departmentId = it, priorityId = 2, assigneeId = TestDatabase.Employee, projectId = id, taskType = "support", dueDate = "2030-02-01" };
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("/api/tasks", Task("Việc trong dự án"))).StatusCode);

        async Task<HttpResponseMessage> SetAsync(string status) => await manager.PutAsJsonAsync($"/api/projects/{id}", Body(it, status: status, revision: (await FindAsync(manager, id)).GetProperty("revision").GetString()));
        await RefusedAsync("OpenTasks", await SetAsync("completed"));
        await RefusedAsync("OpenTasks", await SetAsync("cancelled"));
        await SavedAsync(await SetAsync("on_hold"));

        await db.ExecuteAsync($"UPDATE tasks SET status_id=5 WHERE project_id='{id}'");
        await SavedAsync(await SetAsync("completed"));
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync("/api/tasks", Task("Việc đến muộn"))).StatusCode);
        await SavedAsync(await SetAsync("active"));
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("/api/tasks", Task("Việc sau khi mở lại"))).StatusCode);
    }
}

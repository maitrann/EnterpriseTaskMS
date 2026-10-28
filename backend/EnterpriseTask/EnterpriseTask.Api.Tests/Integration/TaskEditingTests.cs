using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskEditingTests(PostgresFixture postgres)
{
    private async Task<TestDatabase> DatabaseAsync()
    {
        var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($$"""
            INSERT INTO task_statuses (code, name) VALUES
                ('new', 'New'), ('assigned', 'Assigned'), ('in_progress', 'In progress'),
                ('pending_review', 'Review'), ('completed', 'Completed'), ('closed', 'Closed'),
                ('on_hold', 'On hold'), ('cancelled', 'Cancelled'), ('overdue', 'Overdue');
            INSERT INTO task_priorities (code, name, level) VALUES ('medium', 'Medium', 2);
            UPDATE tasks SET status_id = 1, priority_id = 1, security_level = 'confidential';
            INSERT INTO permissions (code, name, module) VALUES ('task.update', 'Update', 'task'), ('task.assign', 'Assign', 'task');
            INSERT INTO role_permissions (role_id, permission_id)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE p.code = 'task.update' OR (r.code = 'admin' AND p.code = 'task.assign');
            INSERT INTO task_assignments (task_id, user_id, assignment_type)
                VALUES ('{{TestDatabase.TaskId}}', '{{TestDatabase.Employee}}', 'assignee');
            """);
        return db;
    }

    private static UpdateTaskRequest Edit() => new(
        "Công việc đã cập nhật", "Mô tả có dấu tiếng Việt", "internal", null, null, 1,
        TestDatabase.Employee, 1, 1, new DateOnly(2026, 10, 21), new DateOnly(2026, 10, 25),
        45, 8, 3, "email", "normal", "confidential", [], [], ["Nhãn mới"], 1);

    [PostgresFact]
    public async Task DetailConcealsInaccessibleAndMissingTasks_AndFiltersElevatedReaderById()
    {
        await using var db = await DatabaseAsync();
        var missing = Guid.NewGuid();
        await db.ExecuteAsync("INSERT INTO tasks (code, title) VALUES ('OTHER', 'Other task');");
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/tasks/{TestDatabase.TaskId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/tasks/{missing}")).StatusCode);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var response = await admin.GetAsync($"/api/tasks/{TestDatabase.TaskId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TestDatabase.TaskId, (await BodyAsync(response)).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/tasks/{missing}")).StatusCode);
    }

    [PostgresFact]
    public async Task UpdatePersistsAcrossFreshHttpClientIncludingDatesTagsAssignmentsAndNullClearing()
    {
        await using var db = await DatabaseAsync();
        await using var factory = new ApiFactory(db);
        using (var writer = factory.CreateApiClient(TestDatabase.Admin, "admin"))
            Assert.Equal(HttpStatusCode.NoContent, (await writer.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}",
                Edit() with { CollaboratorIds = [TestDatabase.Owner], WatcherIds = [TestDatabase.Manager] })).StatusCode);
        using var reader = factory.CreateApiClient(TestDatabase.Owner);
        var result = await BodyAsync(await reader.GetAsync($"/api/tasks/{TestDatabase.TaskId}"));
        Assert.Equal("Công việc đã cập nhật", result.GetProperty("title").GetString());
        Assert.Equal("Mô tả có dấu tiếng Việt", result.GetProperty("description").GetString());
        Assert.Equal("2026-10-21", result.GetProperty("startDate").GetString());
        Assert.Equal("2026-10-25", result.GetProperty("dueDate").GetString());
        Assert.Equal(45, result.GetProperty("progress").GetInt32());
        Assert.Equal(8, result.GetProperty("estimatedHours").GetDecimal());
        Assert.Equal(3, result.GetProperty("actualHours").GetDecimal());
        Assert.Equal(TestDatabase.Employee, result.GetProperty("assigneeId").GetGuid());
        Assert.Equal(TestDatabase.Owner, Assert.Single(result.GetProperty("collaboratorIds").EnumerateArray()).GetGuid());
        Assert.Equal(TestDatabase.Manager, Assert.Single(result.GetProperty("watcherIds").EnumerateArray()).GetGuid());
        Assert.Equal("Nhãn mới", Assert.Single(result.GetProperty("tags").EnumerateArray()).GetString());
        using var writerAgain = factory.CreateApiClient(TestDatabase.Admin, "admin");
        Assert.Equal(HttpStatusCode.NoContent, (await writerAgain.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}",
            Edit() with { Description = null, StartDate = null, DueDate = null, EstimatedHours = null, Tags = [], ExpectedRevision = 2 })).StatusCode);
        var cleared = await BodyAsync(await reader.GetAsync($"/api/tasks/{TestDatabase.TaskId}"));
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("description").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("startDate").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("dueDate").ValueKind);
        Assert.Equal(0, cleared.GetProperty("tags").GetArrayLength());
        Assert.Equal(0, cleared.GetProperty("collaboratorIds").GetArrayLength());
    }

    [PostgresFact]
    public async Task InvalidEditsReturnBadRequestWithoutChangingData()
    {
        await using var db = await DatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Admin, "admin");
        foreach (var request in new[] {
            Edit() with { Title = "   " }, Edit() with { Title = new string('x', 301) },
            Edit() with { Progress = 101 }, Edit() with { Progress = -1 },
            Edit() with { StatusId = null }, Edit() with { DueDate = new DateOnly(2026, 10, 20) },
            Edit() with { EstimatedHours = -1 }, Edit() with { ActualHours = -1 } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", request)).StatusCode);
        Assert.Equal("Công việc kiểm thử", await db.ScalarAsync<string>("SELECT title FROM tasks;"));
    }

    [PostgresFact]
    public async Task UpdateRequiresPermissionAndResourceAccess_AndInvalidTransitionConflicts()
    {
        await using var db = await DatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", Edit())).StatusCode);
        await db.ExecuteAsync("DELETE FROM role_permissions WHERE role_id = 2 AND permission_id IN (SELECT id FROM permissions WHERE code = 'task.update');");
        using var owner = factory.CreateApiClient(TestDatabase.Owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", Edit())).StatusCode);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", Edit() with { StatusId = 6 })).StatusCode);
        Assert.Equal("Công việc kiểm thử", await db.ScalarAsync<string>("SELECT title FROM tasks;"));
    }

    [PostgresFact]
    public async Task ContentEditCanRetainExistingAssigneeWithoutAssignPermission_ButChangingPeopleIsDenied()
    {
        await using var db = await DatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", Edit())).StatusCode);
        foreach (var request in new[] { Edit() with { ExpectedRevision = 2, AssigneeId = null }, Edit() with { ExpectedRevision = 2, CollaboratorIds = [TestDatabase.Manager] }, Edit() with { ExpectedRevision = 2, WatcherIds = [TestDatabase.Manager] } })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", request)).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM task_assignments;"));
    }

    [PostgresFact]
    public async Task SecurityLevelEditUpdatesConfidentialFlagAndChangesManagerVisibility()
    {
        await using var db = await DatabaseAsync();
        await db.ExecuteAsync("UPDATE tasks SET is_confidential = FALSE, security_level = 'internal';");
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/tasks/{TestDatabase.TaskId}")).StatusCode);
        using var owner = factory.CreateApiClient(TestDatabase.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", Edit() with { ExpectedRevision = 2 })).StatusCode);
        Assert.True(await db.ScalarAsync<bool>("SELECT is_confidential FROM tasks;"));
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/tasks/{TestDatabase.TaskId}")).StatusCode);
    }

    [PostgresFact]
    public async Task LateTagFailureRollsBackContentAndAssignments_AndRetryPersists()
    {
        await using var db = await DatabaseAsync();
        await db.ExecuteAsync("""
            CREATE FUNCTION reject_test_task_tag() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected task tag failure' USING ERRCODE = '23514'; END; $$;
            CREATE TRIGGER reject_test_task_tag BEFORE INSERT ON task_tags FOR EACH ROW EXECUTE FUNCTION reject_test_task_tag();
            """);
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var commands = new PostgresTaskCommands(context, new PostgresTaskAccessReader(context));
        var result = await commands.UpdateAsync(TestDatabase.Admin, TestDatabase.TaskId,
            Edit() with { AssigneeId = TestDatabase.Manager }, CancellationToken.None);
        Assert.Equal(TaskCommandResult.Conflict, result); // Known DB invariant errors now map to HTTP 409 after rollback.
        Assert.Equal("Công việc kiểm thử", await db.ScalarAsync<string>("SELECT title FROM tasks;"));
        Assert.Equal(TestDatabase.Employee, await db.ScalarAsync<Guid>("SELECT user_id FROM task_assignments;"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM tags;"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM task_activities;"));
        await db.ExecuteAsync("DROP TRIGGER reject_test_task_tag ON task_tags;");
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Admin, "admin");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}", Edit())).StatusCode);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}

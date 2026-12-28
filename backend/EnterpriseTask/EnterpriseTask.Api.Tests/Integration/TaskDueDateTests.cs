using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P3-04: moving a deadline on the calendar.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskDueDateTests(PostgresFixture postgres)
{
    [PostgresFact]
    public async Task OnlyWhoSetsTheDeadlineMovesIt_AndNothingElseChanges()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        await db.ExecuteAsync("UPDATE tasks SET start_date=current_date WHERE code='CV-1'");
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        var today = await db.ScalarAsync<DateTime>("SELECT current_date::timestamp");
        string Day(int add) => today.AddDays(add).ToString("yyyy-MM-dd");
        var task = await db.ScalarAsync<Guid>("SELECT id FROM tasks WHERE code='CV-1'");
        async Task<JsonElement> ReadAsync(Guid id) => JsonDocument.Parse(await manager.GetStringAsync($"/api/tasks/{id}")).RootElement.Clone();
        async Task<HttpStatusCode> MoveAsync(HttpClient client, Guid id, string? due, long? revision)
            => (await client.PutAsJsonAsync($"/api/tasks/{id}/due-date", new { dueDate = due, expectedRevision = revision })).StatusCode;

        var before = await ReadAsync(task);
        var revision = before.GetProperty("revision").GetInt64();
        Assert.Equal(HttpStatusCode.Forbidden, await MoveAsync(employee, task, Day(9), revision));
        Assert.Equal(HttpStatusCode.BadRequest, await MoveAsync(manager, task, null, revision));
        Assert.Equal(HttpStatusCode.Conflict, await MoveAsync(manager, task, Day(-1), revision)); // before the start date
        Assert.Equal(HttpStatusCode.NotFound, await MoveAsync(manager, Guid.NewGuid(), Day(9), 1));
        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(manager, task, Day(9), revision));
        Assert.Equal(HttpStatusCode.Conflict, await MoveAsync(manager, task, Day(10), revision)); // someone changed it since

        var after = await ReadAsync(task);
        Assert.StartsWith(Day(9), after.GetProperty("dueDate").GetString());
        foreach (var field in new[] { "title", "statusId", "progress", "assigneeId", "projectId", "startDate" })
            Assert.Equal(before.GetProperty(field).ToString(), after.GetProperty(field).ToString());
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM audit_logs WHERE entity_id='{task}' AND action='task.due_date_changed' AND actor_id='{TestDatabase.Manager}'"));

        var completed = await db.ScalarAsync<Guid>("SELECT id FROM tasks WHERE code='CV-4'");
        Assert.Equal(HttpStatusCode.Conflict, await MoveAsync(manager, completed, Day(9), (await ReadAsync(completed)).GetProperty("revision").GetInt64()));
    }
}

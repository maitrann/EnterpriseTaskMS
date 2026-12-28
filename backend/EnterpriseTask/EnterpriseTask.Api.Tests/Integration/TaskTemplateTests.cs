using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Application.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

public sealed class TaskScheduleTests
{
    [Theory]
    [InlineData("weekly", 1, "2027-01-03", "2026-12-28", "2027-01-04")] // Sunday
    [InlineData("weekly", 1, "2027-01-04", "2027-01-04", "2027-01-04")] // Monday itself
    [InlineData("weekly", 7, "2027-01-04", "2027-01-03", "2027-01-10")]
    [InlineData("monthly", 31, "2027-02-27", "2027-01-31", "2027-02-28")]
    [InlineData("monthly", 31, "2027-02-28", "2027-02-28", "2027-02-28")]
    [InlineData("monthly", 30, "2028-03-01", "2028-02-29", "2028-03-30")]
    [InlineData("monthly", 1, "2027-12-15", "2027-12-01", "2028-01-01")]
    [InlineData("monthly", 30, "2027-01-31", "2027-01-30", "2027-02-28")]
    public void FindsTheDaysAroundADate(string kind, int day, string on, string latest, string next)
        => Assert.Equal((DateOnly.Parse(latest), DateOnly.Parse(next)), (TaskSchedule.Latest(kind, day, DateOnly.Parse(on)), TaskSchedule.Next(kind, day, DateOnly.Parse(on))));

    [Fact]
    public void TitleNamesThePeriod()
        => Assert.Equal("Báo cáo 12/2026, tuần 53, 01/01/2027, kỳ 01/2027", TaskSchedule.FillTitle(" Báo cáo {tháng trước}, tuần {tuần}, {ngày}, kỳ {Tháng} ", new(2027, 1, 1)));
}

/// <summary>P3-06: who may write templates, and what the schedule creates.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskTemplateTests(PostgresFixture postgres)
{
    private static readonly DateOnly First = new(2030, 1, 31);

    private static object Body(long department, string? kind = null, int? day = null, object? content = null) => new
    {
        name = " Báo cáo tháng ", departmentId = department, repeatKind = kind, repeatDay = day,
        content = content ?? new { title = "Báo cáo {tháng}", taskType = "reporting", assigneeId = TestDatabase.Employee, collaboratorIds = new[] { TestDatabase.Owner }, priorityId = 2, dueInDays = 5, tags = new[] { "Định kỳ" } }
    };
    private static async Task<JsonElement[]> ListAsync(HttpClient client) => JsonDocument.Parse(await client.GetStringAsync("/api/task-templates")).RootElement.Clone().EnumerateArray().ToArray();
    private static async Task<int> RunAsync(ApiFactory factory, DateOnly today)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITaskTemplates>().RunAsync(today, default);
    }
    /// <summary>Puts the start of the schedule in the test's own calendar.</summary>
    private static Task StartOnAsync(TestDatabase db, DateOnly day) => db.ExecuteAsync($"UPDATE task_templates SET repeat_since='{day:yyyy-MM-dd}'");
    private static Task<long> CountAsync(TestDatabase db, string where = "true") => db.ScalarAsync<long>($"SELECT count(*) FROM tasks WHERE title LIKE 'Báo cáo %' AND {where}");

    [PostgresFact]
    public async Task TemplatesAreWrittenByWhoAssigns_AndReadByTheDepartment()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        var hr = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='HR'");
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        static async Task<HttpStatusCode> PostAsync(HttpClient client, object body) => (await client.PostAsJsonAsync("/api/task-templates", body)).StatusCode;

        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(manager, Body(it, "monthly", 31)));
        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(admin, Body(hr, content: new { title = "Báo cáo nhân sự" })));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(employee, Body(it)));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(manager, Body(hr)));
        Assert.Equal(HttpStatusCode.Conflict, await PostAsync(manager, Body(it, content: new { title = "A", assigneeId = Guid.NewGuid() })));
        foreach (var bad in new[] { Body(it, "monthly", 32), Body(it, "weekly", 8), Body(it, "weekly"), Body(it, null, 3), Body(it, "daily", 1), Body(it, content: new { title = "" }), Body(it, content: new { title = "A", dueInDays = -1 }) })
            Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(manager, bad));

        var template = Assert.Single(await ListAsync(employee));
        var id = template.GetProperty("id").GetGuid();
        Assert.Equal(("Báo cáo tháng", false), (template.GetProperty("name").GetString(), template.GetProperty("canManage").GetBoolean()));
        Assert.Matches(@"^Báo cáo \d\d/\d{4}$", template.GetProperty("suggested").GetProperty("title").GetString());
        Assert.NotEqual(JsonValueKind.Null, template.GetProperty("nextRun").ValueKind);
        Assert.Equal(2, (await ListAsync(admin)).Length);

        var other = (await ListAsync(admin)).Single(item => item.GetProperty("departmentId").GetInt64() == hr).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync($"/api/task-templates/{other}", Body(it))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync($"/api/task-templates/{id}", Body(hr))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.DeleteAsync($"/api/task-templates/{other}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.DeleteAsync($"/api/task-templates/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/task-templates/{id}", Body(it))).StatusCode);
        Assert.Equal(JsonValueKind.Null, Assert.Single(await ListAsync(manager)).GetProperty("nextRun").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/task-templates/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.DeleteAsync($"/api/task-templates/{id}")).StatusCode);
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE entity_name='task_template'"));
        using var anonymous = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/task-templates")).StatusCode);
    }

    [PostgresFact]
    public async Task EachPeriodCreatesOneTask_AndDowntimeIsMadeUpOnce()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync("/api/task-templates", Body(it, "monthly", 31))).StatusCode);
        await StartOnAsync(db, First.AddDays(-3));

        Assert.Equal(0, await RunAsync(factory, First.AddDays(-1))); // 31 December was before the schedule
        // Two instances at the same moment.
        Assert.Equal(1, (await Task.WhenAll(RunAsync(factory, First), RunAsync(factory, First))).Sum());
        Assert.Equal(0, await RunAsync(factory, First.AddDays(1)));
        Assert.Equal(1L, await CountAsync(db, $"title='Báo cáo 01/2030' AND status_id=2 AND start_date='2030-01-31' AND due_date='2030-02-05' AND created_by='{TestDatabase.Manager}'"));
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM task_assignments a JOIN tasks t ON t.id=a.task_id WHERE t.title='Báo cáo 01/2030'"));
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM notifications n JOIN tasks t ON t.id::text=n.reference_id::text WHERE n.type='task_assigned' AND t.title='Báo cáo 01/2030'"));

        // Off from February to 20 April: only the latest day, March, is created, and it is not born overdue.
        Assert.Equal(1, await RunAsync(factory, new(2030, 4, 20)));
        Assert.Equal(1L, await CountAsync(db, "title='Báo cáo 03/2030' AND due_date='2030-04-20'"));
        Assert.Equal(2L, await CountAsync(db));

        // Deleting the template keeps the work.
        var id = (await ListAsync(manager))[0].GetProperty("id").GetGuid();
        await manager.DeleteAsync($"/api/task-templates/{id}");
        Assert.Equal(0, await RunAsync(factory, new(2030, 4, 30)));
        Assert.Equal(2L, await CountAsync(db));
    }

    [PostgresFact]
    public async Task ARefusedDayIsShown_AndSavingTheTemplateTriesAgain()
    {
        await using var db = await RoleWalkthroughTests.PrepareAsync(postgres);
        var it = await db.ScalarAsync<long>("SELECT id FROM departments WHERE code='IT'");
        await using var factory = new ApiFactory(db);
        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync("/api/task-templates", Body(it, "monthly", 31))).StatusCode);
        var id = (await ListAsync(manager))[0].GetProperty("id").GetGuid();
        await StartOnAsync(db, First);

        // The person who set the schedule is locked: their rights may not be used any more.
        await db.ExecuteAsync($"UPDATE profiles SET is_active=false WHERE id='{TestDatabase.Manager}'");
        Assert.Equal(0, await RunAsync(factory, First));
        Assert.Equal(0, await RunAsync(factory, First));
        Assert.Equal(0L, await CountAsync(db));
        Assert.True((await ListAsync(admin))[0].GetProperty("lastRun").GetProperty("failed").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/task-templates/{id}", Body(it, "monthly", 31))).StatusCode);
        Assert.Equal(1, await RunAsync(factory, First));
        Assert.Equal(1L, await CountAsync(db, $"created_by='{TestDatabase.Admin}'"));

        // Same when the assignee has left; nothing half-made stays behind.
        await db.ExecuteAsync($"UPDATE profiles SET is_active=false WHERE id='{TestDatabase.Employee}'");
        Assert.Equal(0, await RunAsync(factory, new(2030, 2, 28)));
        Assert.Equal((1L, 1L), (await CountAsync(db), await db.ScalarAsync<long>("SELECT count(*) FROM task_template_runs WHERE failed AND task_id IS NULL")));
    }
}

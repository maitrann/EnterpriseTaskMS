using System.Net;
using System.Text.Json;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P2-03 read side: audit-logs scope/roles/validation and the paged task timeline (IDOR, no IP leak).</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuditReadApiTests(PostgresFixture postgres)
{
    private static async Task<TestDatabase> SeedAsync(PostgresFixture postgres)
    {
        var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($$"""
            INSERT INTO departments (company_id, code, name) VALUES (1, 'OTHER', 'Phòng khác');
            INSERT INTO roles (code, name) VALUES ('director', 'Director');
            DELETE FROM user_roles WHERE user_id = '{{TestDatabase.Owner}}';
            INSERT INTO user_roles (user_id, role_id) SELECT '{{TestDatabase.Owner}}', id FROM roles WHERE code = 'director';
            {{TestDatabase.ClearAuditLogsSql}}
            SELECT set_config('app.client_ip', '198.51.100.9', false);
            SELECT set_config('app.user_agent', 'AuditReader/1', false);
            SELECT public.write_audit('dept.one', 'department', '1');
            SELECT public.write_audit('dept.two', 'department', '2');
            SELECT public.write_audit('task.updated', 'task', '{{TestDatabase.TaskId}}', '{"title":"a"}'::jsonb, '{"title":"b"}'::jsonb);
            SELECT public.write_audit('task.priority_changed', 'task', '{{TestDatabase.TaskId}}');
            SELECT public.write_audit('task.status_changed', 'task', '{{TestDatabase.TaskId}}');
            """);
        return db;
    }

    [PostgresFact]
    public async Task AdminSeesAllRowsWithIpAndUserAgent_ManagerOnlyOwnDepartment()
    {
        await using var db = await SeedAsync(postgres);
        await using var factory = new ApiFactory(db);

        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var all = await BodyAsync(await admin.GetAsync("/api/audit-logs?pageSize=100"));
        var adminActions = Actions(all);
        Assert.Contains("dept.one", adminActions);
        Assert.Contains("dept.two", adminActions);
        Assert.Equal(5, all.GetProperty("totalItems").GetInt32());
        var first = all.GetProperty("items")[0];
        Assert.Equal("198.51.100.9", first.GetProperty("ipAddress").GetString());
        Assert.Equal("AuditReader/1", first.GetProperty("userAgent").GetString());

        using var manager = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var scoped = Actions(await BodyAsync(await manager.GetAsync("/api/audit-logs?pageSize=100")));
        Assert.Contains("dept.one", scoped);
        Assert.Contains("task.updated", scoped);
        Assert.DoesNotContain("dept.two", scoped);
        // Filtering on another department's entity returns nothing, not a count leak.
        var other = await BodyAsync(await manager.GetAsync("/api/audit-logs?entityName=department&entityId=2"));
        Assert.Equal(0, other.GetProperty("totalItems").GetInt32());

        // Filters: exact action and "prefix." form.
        Assert.Equal(["task.priority_changed"], Actions(await BodyAsync(await admin.GetAsync("/api/audit-logs?action=task.priority_changed"))));
        Assert.Equal(3, Actions(await BodyAsync(await admin.GetAsync("/api/audit-logs?action=task."))).Length);
    }

    [PostgresFact]
    public async Task EmployeesDirectorsAndAnonymousCannotReadTheAuditLog()
    {
        await using var db = await SeedAsync(postgres);
        await using var factory = new ApiFactory(db);
        using var anonymous = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/audit-logs")).StatusCode);
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/audit-logs")).StatusCode);
        using var director = factory.CreateApiClient(TestDatabase.Owner, "director");
        Assert.Equal(HttpStatusCode.Forbidden, (await director.GetAsync("/api/audit-logs")).StatusCode);
    }

    [PostgresFact]
    public async Task AuditLogQueryRejectsInvalidPagingAndRanges()
    {
        await using var db = await SeedAsync(postgres);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        foreach (var query in new[]
                 {
                     "pageSize=0", "pageSize=101", "page=0",
                     "from=2026-12-10T00:00:00Z&to=2026-12-01T00:00:00Z",
                     "from=2026-01-01T00:00:00Z&to=2026-12-01T00:00:00Z"
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/audit-logs?{query}")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/audit-logs?pageSize=100")).StatusCode);
    }

    [PostgresFact]
    public async Task TaskTimelineIsPagedConcealedAndNeverExposesIpOrUserAgent()
    {
        await using var db = await SeedAsync(postgres);
        await using var factory = new ApiFactory(db);
        var path = $"/api/tasks/{TestDatabase.TaskId}/timeline";

        // The fixture task is confidential and owned by Owner: unrelated users get 404 like task detail.
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await employee.GetAsync($"/api/tasks/{Guid.NewGuid()}/timeline")).StatusCode);
        using var anonymous = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);

        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var page1 = await BodyAsync(await admin.GetAsync($"{path}?pageSize=2"));
        Assert.Equal(3, page1.GetProperty("totalItems").GetInt32());
        Assert.Equal(["task.status_changed", "task.priority_changed"], Actions(page1));
        var page2 = await BodyAsync(await admin.GetAsync($"{path}?pageSize=2&page=2"));
        Assert.Equal(["task.updated"], Actions(page2));
        Assert.Equal(3, page2.GetProperty("totalItems").GetInt32());
        var raw = page1.GetRawText();
        Assert.DoesNotContain("ipAddress", raw);
        Assert.DoesNotContain("userAgent", raw);
        Assert.DoesNotContain("198.51.100.9", raw);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{path}?pageSize=101")).StatusCode);
    }

    private static string[] Actions(JsonElement page)
        => page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("action").GetString()!).ToArray();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}

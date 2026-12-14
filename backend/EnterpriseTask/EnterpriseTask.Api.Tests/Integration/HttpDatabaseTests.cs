using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnterpriseTask.Application.Auth;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Departments;
using EnterpriseTask.Infrastructure.Departments;
using EnterpriseTask.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class HttpDatabaseTests(PostgresFixture postgres)
{
    [PostgresFact]
    public async Task AnonymousCannotReadAdminDepartments()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/departments")).StatusCode);
    }

    [PostgresFact]
    public async Task EmployeeCannotMutateDepartments_AndNoAuditOrDepartmentIsWritten()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Employee);
        var response = await client.PostAsJsonAsync("/api/departments", new { companyId = 1, code = "DENIED", name = "Phòng không được phép" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM departments;"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
    }

    [PostgresFact]
    public async Task AdminDepartmentLifecyclePersistsActorAndBeforeAfterAudit()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var create = await client.PostAsJsonAsync("/api/departments", new
        {
            companyId = 1, code = "AUDIT", name = "Phòng điều phối", description = "Kiểm tra tiếng Việt"
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await BodyAsync(create)).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"/api/departments/{id}",
            new { code = "AUDIT", name = "Phòng điều phối mới", parentDepartmentId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"/api/departments/{id}/manager",
            new { managerId = TestDatabase.Manager })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/departments/{id}/deactivate", null)).StatusCode);

        var audit = await db.ScalarAsync<string>($$"""
            SELECT jsonb_agg(jsonb_build_object('actor', actor_id, 'action', action,
                'entity', entity_name, 'id', entity_id, 'old', old_value, 'new', new_value))::text
            FROM audit_logs WHERE entity_id = '{{id}}';
            """);
        using var document = JsonDocument.Parse(audit);
        var entries = document.RootElement.EnumerateArray().ToArray();
        Assert.Equal(4, entries.Length);
        Assert.All(entries, entry =>
        {
            Assert.Equal(TestDatabase.Admin, entry.GetProperty("actor").GetGuid());
            Assert.Equal("department", entry.GetProperty("entity").GetString());
            Assert.Equal(id.ToString(), entry.GetProperty("id").GetString());
        });
        JsonElement Event(string action) => Assert.Single(entries, entry => entry.GetProperty("action").GetString() == action);
        Assert.Equal(JsonValueKind.Null, Event("department.created").GetProperty("old").ValueKind);
        Assert.Equal("Phòng điều phối", Event("department.created").GetProperty("new").GetProperty("name").GetString());
        Assert.Equal("Phòng điều phối", Event("department.updated").GetProperty("old").GetProperty("name").GetString());
        Assert.Equal("Phòng điều phối mới", Event("department.updated").GetProperty("new").GetProperty("name").GetString());
        Assert.Equal(TestDatabase.Manager, Event("department.manager_assigned").GetProperty("new").GetProperty("managerId").GetGuid());
        Assert.False(Event("department.deactivated").GetProperty("new").GetProperty("isActive").GetBoolean());
        Assert.False(await db.ScalarAsync<bool>($"SELECT is_active FROM departments WHERE id = {id};"));
    }

    [PostgresFact]
    public async Task DeactivateIgnoresArchivedTasksButStillBlocksOpenTasks()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var create = await client.PostAsJsonAsync("/api/departments", new { companyId = 1, code = "ARCH", name = "Phòng lưu trữ" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await BodyAsync(create)).GetProperty("id").GetInt64();
        await db.ExecuteAsync($$"""
            INSERT INTO tasks (id, code, title, department_id, created_by, archived_at, archived_by)
            VALUES ('cccccccc-cccc-cccc-cccc-cccccccccc01', 'ARCH-1', 'Đã lưu trữ', {{id}}, '{{TestDatabase.Admin}}', now(), '{{TestDatabase.Admin}}'),
                   ('cccccccc-cccc-cccc-cccc-cccccccccc02', 'ARCH-2', 'Còn mở', {{id}}, '{{TestDatabase.Admin}}', NULL, NULL);
            """);

        // Negative: one open (not archived, not closed) task still blocks deactivation, and the list counts only it.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/departments/{id}/deactivate", null)).StatusCode);
        Assert.True(await db.ScalarAsync<bool>($"SELECT is_active FROM departments WHERE id = {id};"));
        var list = await BodyAsync(await client.GetAsync("/api/departments?includeInactive=true"));
        var row = list.EnumerateArray().Single(d => d.GetProperty("id").GetInt64() == id);
        Assert.Equal(1, row.GetProperty("activeTaskCount").GetInt32());

        // Positive: once the remaining task is archived too, deactivation succeeds.
        await db.ExecuteAsync($"UPDATE tasks SET archived_at = now(), archived_by = '{TestDatabase.Admin}' WHERE code = 'ARCH-2';");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/departments/{id}/deactivate", null)).StatusCode);
        Assert.False(await db.ScalarAsync<bool>($"SELECT is_active FROM departments WHERE id = {id};"));
    }

    [PostgresFact]
    public async Task DepartmentHierarchyCycleReturnsConflictWithoutAdditionalAudit()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync("INSERT INTO departments (company_id, name, parent_department_id) VALUES (1, 'Child', 1);");
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Admin, "admin");
        var response = await client.PutAsJsonAsync("/api/departments/1", new { code = "BASE", name = "Base", parentDepartmentId = 2 });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(await db.ScalarAsync<bool>("SELECT parent_department_id IS NULL FROM departments WHERE id = 1;"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
    }

    [PostgresFact]
    public async Task UnrelatedEmployeeCannotListOrCommentOnConfidentialTask()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Employee);
        var list = await client.GetAsync("/api/tasks");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(0, (await BodyAsync(list)).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/comments",
            new { content = "Không được phép" })).StatusCode);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM task_comments;"));
    }

    [PostgresFact]
    public async Task DepartmentManagerCannotAccessUnrelatedConfidentialTask()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Manager, "manager");
        var response = await client.GetAsync("/api/tasks");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await BodyAsync(response)).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/comments",
            new { content = "Confidential" })).StatusCode);
    }

    [PostgresFact]
    public async Task AssignedEmployeeCanReadAndCommentOnConfidentialTask()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($"INSERT INTO task_assignments (task_id, user_id, assignment_type) VALUES ('{TestDatabase.TaskId}', '{TestDatabase.Employee}', 'assignee');");
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Employee);
        var response = await client.GetAsync("/api/tasks");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TestDatabase.TaskId, Assert.Single((await BodyAsync(response)).GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/comments",
            new { content = "Đã nhận công việc" })).StatusCode);
        Assert.Equal("Đã nhận công việc", await db.ScalarAsync<string>("SELECT content FROM task_comments;"));
    }

    [PostgresFact]
    public async Task MissingCommentPermissionDeniesEvenTaskOwner()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync("DELETE FROM role_permissions WHERE role_id = 2;");
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/comments",
            new { content = "Permission denied" })).StatusCode);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM task_comments;"));
    }

    [PostgresFact]
    public async Task LockedProfileAndStaleRoleClaimsFailBearerValidation()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Employee);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        await db.ExecuteAsync($"UPDATE profiles SET is_active = FALSE WHERE id = '{TestDatabase.Employee}';");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        await db.ExecuteAsync($"UPDATE profiles SET is_active = TRUE WHERE id = '{TestDatabase.Employee}'; DELETE FROM user_roles WHERE user_id = '{TestDatabase.Employee}';");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [PostgresFact]
    public async Task RefreshRotatesHashedTokenRejectsReplayAndIssuesUsableAccessToken()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var original = await SeedSessionAsync(db);
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient();
        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = original });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var result = await BodyAsync(refresh);
        var next = result.GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(original, next);
        Assert.True(await db.ScalarAsync<bool>($"SELECT revoked_at IS NOT NULL AND replaced_by_session_id IS NOT NULL FROM auth_refresh_sessions WHERE token_hash = '{Hash(original)}';"));
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM auth_refresh_sessions WHERE token_hash = '{Hash(next)}' AND revoked_at IS NULL;"));
        Assert.Equal(0L, await db.ScalarAsync<long>($"SELECT count(*) FROM auth_refresh_sessions WHERE token_hash IN ('{original}', '{next}');"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = original })).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [PostgresFact]
    public async Task ConcurrentRefreshHasExactlyOneWinner()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var original = await SeedSessionAsync(db);
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient();
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = original })));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Unauthorized);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM auth_refresh_sessions WHERE revoked_at IS NULL;"));
        foreach (var response in responses) response.Dispose();
    }

    [PostgresFact]
    public async Task LogoutRevokesOnlyMatchingFamilyIncludingRotatedDescendant()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var original = await SeedSessionAsync(db);
        var otherFamily = await SeedSessionAsync(db);
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient();
        var next = (await BodyAsync(await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = original })))
            .GetProperty("refreshToken").GetString()!;
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = original })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = original })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = next })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = otherFamily })).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM auth_refresh_sessions WHERE revoked_at IS NULL;"));
    }

    [PostgresFact]
    public async Task InvalidExpiredAndInactiveRefreshSessionsAreRejectedWithoutIssuingTokens()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var expired = await SeedSessionAsync(db);
        await db.ExecuteAsync("UPDATE auth_refresh_sessions SET expires_at = now() - interval '1 day';");
        var inactive = await SeedSessionAsync(db);
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient();
        // Check expiry while the profile is active, so account lock cannot mask it.
        foreach (var token in new[] { "unknown", expired, "" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = token })).StatusCode);
        await db.ExecuteAsync($"UPDATE profiles SET is_active = FALSE WHERE id = '{TestDatabase.Employee}';");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = inactive })).StatusCode);
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM auth_refresh_sessions;"));
    }

    [PostgresFact]
    public async Task AuditInsertFailureRollsBackDepartmentCreateAndUpdate()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync("""
            CREATE FUNCTION reject_test_audit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected audit failure' USING ERRCODE = '23514'; END; $$;
            CREATE TRIGGER reject_test_audit BEFORE INSERT ON audit_logs FOR EACH ROW EXECUTE FUNCTION reject_test_audit();
            """);
        await using var context = Context(db);
        var commands = new PostgresDepartmentAdministrationCommands(context);
        var scope = UserScope.FromRoleCodes(TestDatabase.Admin, 1, ["admin"]);
        var createFailure = await Assert.ThrowsAsync<PostgresException>(() => commands.CreateAsync(scope,
            new DepartmentCreateRequest(1, "ROLLBACK", "Không được lưu", null, null, null), CancellationToken.None));
        Assert.Equal("Injected audit failure", createFailure.MessageText);
        var updateFailure = await Assert.ThrowsAsync<PostgresException>(() => commands.UpdateAsync(scope, 1,
            new DepartmentUpdateRequest("CHANGED", "Không được cập nhật", null, null), CancellationToken.None));
        Assert.Equal("Injected audit failure", updateFailure.MessageText);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM departments;"));
        Assert.Equal("Phòng kiểm thử", await db.ScalarAsync<string>("SELECT name FROM departments WHERE id = 1;"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
    }

    [PostgresFact]
    public async Task RefreshReplacementFailureRollsBackRevocationAndAllowsRetry()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var token = await SeedSessionAsync(db);
        await db.ExecuteAsync("""
            CREATE FUNCTION reject_test_session() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected refresh insert failure' USING ERRCODE = '23514'; END; $$;
            CREATE TRIGGER reject_test_session BEFORE INSERT ON auth_refresh_sessions FOR EACH ROW EXECUTE FUNCTION reject_test_session();
            """);
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient();
        using (var scope = factory.Services.CreateScope())
        {
            var failure = await Assert.ThrowsAsync<PostgresException>(() => scope.ServiceProvider.GetRequiredService<IAuthService>().RefreshAsync(token, CancellationToken.None));
            Assert.Equal("Injected refresh insert failure", failure.MessageText);
        }
        Assert.True(await db.ScalarAsync<bool>("SELECT revoked_at IS NULL AND replaced_by_session_id IS NULL FROM auth_refresh_sessions;"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM auth_refresh_sessions;"));
        await db.ExecuteAsync("DROP TRIGGER reject_test_session ON auth_refresh_sessions;");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = token })).StatusCode);
    }

    private static ApplicationDbContext Context(TestDatabase db) => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);

    private static async Task<string> SeedSessionAsync(TestDatabase db)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        await db.ExecuteAsync($"INSERT INTO auth_refresh_sessions (user_id, token_hash, family_id, expires_at) VALUES ('{TestDatabase.Employee}', '{Hash(token)}', '{Guid.NewGuid()}', now() + interval '1 day');");
        return token;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}

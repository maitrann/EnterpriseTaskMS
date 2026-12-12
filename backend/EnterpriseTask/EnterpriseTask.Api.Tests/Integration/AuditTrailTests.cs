using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Api.Middleware;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P2-03 central audit: coverage, attribution, correlation, redaction, append-only, rollback and RLS scope.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuditTrailTests(PostgresFixture postgres)
{
    private static readonly string Admin = TestDatabase.Admin.ToString();
    private static readonly string Employee = TestDatabase.Employee.ToString();
    private static readonly string Manager = TestDatabase.Manager.ToString();
    private static readonly string Task = TestDatabase.TaskId.ToString();

    [PostgresFact]
    public async Task UserAdministrationMutationsWriteExactlyOneAttributedCorrelatedEventEach()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync("INSERT INTO departments (company_id, code, name) VALUES (1, 'SCOPE', 'Phòng phạm vi');");
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Admin, "admin");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("EtmsAuditTest/1.0");

        var responses = new List<HttpResponseMessage>
        {
            await client.PostAsync($"/api/users/{Employee}/lock", null),
            await client.PostAsync($"/api/users/{Employee}/unlock", null),
            await client.PostAsJsonAsync($"/api/users/{Employee}/roles", new { roleId = 3 }),
            await client.DeleteAsync($"/api/users/{Employee}/roles/3"),
            await client.PostAsJsonAsync($"/api/users/{Employee}/department-scopes", new { departmentId = 2 }),
            await client.DeleteAsync($"/api/users/{Employee}/department-scopes/2")
        };
        Assert.All(responses, response => Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString()));

        var rows = await RowsAsync(db, "entity_name = 'user'");
        Assert.Equal(
            ["user.locked", "user.unlocked", "user.role_assigned", "user.role_removed", "user.scope_assigned", "user.scope_removed"],
            rows.Select(row => row.GetProperty("action").GetString()).ToArray());
        var headers = responses.Select(response => response.Headers.GetValues(AuditRequestMiddleware.HeaderName).Single()).ToArray();
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            Assert.Equal(Admin, row.GetProperty("actor").GetString());
            Assert.Equal(Employee, row.GetProperty("entity_id").GetString());
            Assert.Equal(1, row.GetProperty("department").GetInt64());
            Assert.Equal(headers[index], row.GetProperty("correlation").GetString());
            // TestServer has no socket, so the remote IP is empty here; IP storage is covered in the SQL test below.
            Assert.Equal("EtmsAuditTest/1.0", row.GetProperty("ua").GetString());
            Assert.True(row.GetProperty("retention_days").GetInt32() is 365);
        }
        Assert.Equal(6, headers.Distinct().Count());
        Assert.Equal(2, rows[4].GetProperty("related").GetInt64());
    }

    [PostgresFact]
    public async Task DeniedAdministrationWritesNoAuditRow()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(db);
        using var client = factory.CreateApiClient(TestDatabase.Manager, "manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/users/{Employee}/lock", null)).StatusCode);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
    }

    [PostgresFact]
    public async Task RolledBackMutationLeavesNoPhantomAuditEvent()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var connection = new NpgsqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await Execute(connection, transaction, $"SELECT set_config('request.jwt.claim.sub', '{Admin}', true);");
            await Execute(connection, transaction, $"INSERT INTO user_roles (user_id, role_id) VALUES ('{Employee}', 3);");
            await Execute(connection, transaction, $"UPDATE tasks SET title = 'Đổi tên' WHERE id = '{Task}';");
            Assert.Equal(2L, await Scalar<long>(connection, transaction, "SELECT count(*) FROM audit_logs;"));
            await transaction.RollbackAsync();
        }
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));

        // A failing statement after the audit insert aborts the whole unit as well.
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync($"""
            DO $$ BEGIN
              INSERT INTO user_roles (user_id, role_id) VALUES ('{Employee}', 3);
              INSERT INTO user_roles (user_id, role_id) VALUES ('{Employee}', 999999);
            END $$;
            """));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
    }

    [PostgresFact]
    public async Task AuditLogIsAppendOnlyExceptActorCascadeOnProfileDeletion()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($"SELECT public.write_audit('test.event', 'task', '{Task}', NULL, '{{\"a\":1}}'::jsonb);");
        var update = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("UPDATE audit_logs SET action = 'forged';"));
        Assert.Equal("42501", update.SqlState);
        var delete = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("DELETE FROM audit_logs;"));
        Assert.Equal("42501", delete.SqlState);
        Assert.Equal("test.event", await db.ScalarAsync<string>("SELECT action FROM audit_logs;"));

        // Deleting an actor profile keeps the event and only clears the actor (FK ON DELETE SET NULL).
        await db.ExecuteAsync($"""
            SELECT set_config('request.jwt.claim.sub', '{Employee}', false);
            SELECT public.write_audit('test.actor', 'task', '{Task}');
            SELECT set_config('request.jwt.claim.sub', '', false);
            DELETE FROM user_roles WHERE user_id = '{Employee}';
            DELETE FROM profiles WHERE id = '{Employee}';
            """);
        // test.event + test.actor + the user.role_removed event of the cleanup itself; nothing was deleted.
        Assert.Equal(3L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action = 'user.role_removed';"));
        Assert.True(await db.ScalarAsync<bool>("SELECT actor_id IS NULL FROM audit_logs WHERE action = 'test.actor';"));
    }

    [PostgresFact]
    public async Task RedactionDropsSecretsAndReplacesFreeTextWithLength()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($$"""
            INSERT INTO tasks (id, code, title, description, department_id, created_by)
            VALUES ('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'TEST-2', 'Có mô tả', 'Nội dung bí mật dài', 1, '{{Admin}}');
            SELECT public.write_audit('test.secret', 'attachment', 'x', NULL,
              '{"taskId":"{{Task}}","password":"p","refresh_token":"t","storageKey":"k","nested":{"apiKey":"a","keep":1},"body":"xin chào"}'::jsonb);
            """);
        var created = await db.ScalarAsync<string>("SELECT new_value::text FROM audit_logs WHERE action = 'task.created';");
        using (var document = JsonDocument.Parse(created))
        {
            var value = document.RootElement;
            Assert.False(value.TryGetProperty("description", out _));
            Assert.Equal(19, value.GetProperty("descriptionLength").GetInt32());
            Assert.Equal("Có mô tả", value.GetProperty("title").GetString());
            Assert.False(value.TryGetProperty("created_at", out _));
        }
        var secret = await db.ScalarAsync<string>("SELECT new_value::text FROM audit_logs WHERE action = 'test.secret';");
        Assert.DoesNotContain("password", secret);
        Assert.DoesNotContain("token", secret);
        Assert.DoesNotContain("storageKey", secret);
        Assert.DoesNotContain("apiKey", secret);
        Assert.DoesNotContain("xin chào", secret);
        using (var document = JsonDocument.Parse(secret))
        {
            Assert.Equal(1, document.RootElement.GetProperty("nested").GetProperty("keep").GetInt32());
            Assert.Equal(8, document.RootElement.GetProperty("bodyLength").GetInt32());
        }
        // The attachment row is scoped to its task even though its entity is not a task.
        Assert.Equal(TestDatabase.TaskId, await db.ScalarAsync<Guid>("SELECT task_id FROM audit_logs WHERE action = 'test.secret';"));
    }

    [PostgresFact]
    public async Task TaskFieldAssignmentAndExtensionChangesAreEachAuditedOnce()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($"""
            BEGIN;
            SELECT set_config('request.jwt.claim.sub', '{Owner}', true);
            SELECT set_config('app.correlation_id', '0f0f0f0f-0000-0000-0000-000000000001', true);
            SELECT set_config('app.client_ip', '203.0.113.7', true);
            UPDATE tasks SET title = 'Tiêu đề mới', description = 'abc', estimated_hours = 5 WHERE id = '{Task}';
            INSERT INTO task_assignments (task_id, user_id, assignment_type) VALUES ('{Task}', '{Employee}', 'assignee');
            DELETE FROM task_assignments WHERE task_id = '{Task}' AND user_id = '{Employee}';
            INSERT INTO task_extension_requests (id, task_id, requested_due_date, reason, requested_by_user_id)
            VALUES ('cccccccc-cccc-cccc-cccc-cccccccccccc', '{Task}', '2027-01-31', 'Cần thêm thời gian', '{Owner}');
            UPDATE task_extension_requests SET status = 'approved', reviewed_by_user_id = '{Admin}' WHERE id = 'cccccccc-cccc-cccc-cccc-cccccccccccc';
            COMMIT;
            """);
        var rows = await RowsAsync(db, "true");
        Assert.Equal(
            ["task.updated", "task.assignment_added", "task.assignment_removed", "task.extension_requested", "task.extension_reviewed"],
            rows.Select(row => row.GetProperty("action").GetString()).ToArray());
        Assert.All(rows, row =>
        {
            Assert.Equal(Task, row.GetProperty("task").GetString());
            Assert.Equal(1, row.GetProperty("department").GetInt64());
            Assert.Equal("0f0f0f0f-0000-0000-0000-000000000001", row.GetProperty("correlation").GetString());
            Assert.Equal(Owner, row.GetProperty("actor").GetString());
            Assert.Equal("203.0.113.7", row.GetProperty("ip").GetString());
        });
        var updated = rows[0].GetProperty("new");
        Assert.Equal("Tiêu đề mới", updated.GetProperty("title").GetString());
        Assert.Equal(3, updated.GetProperty("descriptionLength").GetInt32());
        Assert.False(rows[3].GetProperty("new").TryGetProperty("reason", out _));
        Assert.Equal("assignee", rows[1].GetProperty("new").GetProperty("assignmentType").GetString());
    }

    [PostgresFact]
    public async Task InterDepartmentRequestEventsCarryBothDepartmentsAndSkipMessageOnlyUpdates()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync($"""
            INSERT INTO departments (company_id, code, name) VALUES (1, 'TARGET', 'Phòng nhận');
            BEGIN;
            SELECT set_config('request.jwt.claim.sub', '{Employee}', true);
            INSERT INTO inter_department_requests (id, code, type, title, description, requester_department_id, requester_user_id,
              target_department_id, due_date)
            VALUES ('dddddddd-dddd-dddd-dddd-dddddddddddd', 'IR-T', enum_first(NULL::inter_request_type), 'Phiếu', 'Mô tả phiếu', 1,
              '{Employee}', 2, '2027-01-31');
            UPDATE inter_department_requests SET latest_message = 'chỉ đổi tin nhắn' WHERE code = 'IR-T';
            UPDATE inter_department_requests SET status = 'received' WHERE code = 'IR-T';
            UPDATE inter_department_requests SET owner_id = '{Manager}', status = 'processing' WHERE code = 'IR-T';
            INSERT INTO inter_request_messages (request_id, author_user_id, author_name, author_role, body)
            VALUES ('dddddddd-dddd-dddd-dddd-dddddddddddd', '{Employee}', 'NV', enum_first(NULL::request_message_role), 'Nội dung trao đổi');
            COMMIT;
            """);
        var rows = await RowsAsync(db, "entity_name = 'inter_request'");
        Assert.Equal(
            ["inter_request.created", "inter_request.status_changed", "inter_request.owner_assigned", "inter_request.message_added"],
            rows.Select(row => row.GetProperty("action").GetString()).ToArray());
        Assert.All(rows, row =>
        {
            Assert.Equal(1, row.GetProperty("department").GetInt64());
            Assert.Equal(2, row.GetProperty("related").GetInt64());
            Assert.Equal(Employee, row.GetProperty("actor").GetString());
        });
        Assert.DoesNotContain("Nội dung trao đổi", rows[3].GetRawText());
        Assert.DoesNotContain("Mô tả phiếu", rows[0].GetRawText());
    }

    [PostgresFact]
    public async Task RowLevelSecurityLimitsManagersToTheirDepartmentsAndHidesAuditFromEmployees()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await db.ExecuteAsync("""
            INSERT INTO departments (company_id, code, name) VALUES (1, 'OTHER', 'Phòng khác');
            SELECT public.write_audit('test.own', 'department', '1');
            SELECT public.write_audit('test.other', 'department', '2');
            SELECT public.write_audit('test.related', 'inter_request', 'r', NULL, '{"targetDepartmentId":1}'::jsonb, NULL, 2);
            """);
        Assert.Equal(3L, await CountAsAsync(db, Admin));
        Assert.Equal(["test.own", "test.related"], await ActionsAsAsync(db, Manager));
        Assert.Equal(0L, await CountAsAsync(db, Employee));

        // A department scope grant widens the manager view; removing the manager role removes it all.
        await db.ExecuteAsync($"INSERT INTO user_department_scopes (user_id, department_id) VALUES ('{Manager}', 2);");
        Assert.Contains("test.other", await ActionsAsAsync(db, Manager));
        await db.ExecuteAsync($"DELETE FROM user_roles WHERE user_id = '{Manager}';");
        Assert.Empty(await ActionsAsAsync(db, Manager));
    }

    private static readonly string Owner = TestDatabase.Owner.ToString();

    private static async Task<JsonElement[]> RowsAsync(TestDatabase db, string where)
    {
        var json = await db.ScalarAsync<string>($"""
            SELECT coalesce(jsonb_agg(jsonb_build_object(
                'action', action, 'actor', actor_id, 'entity_id', entity_id, 'task', task_id, 'department', department_id,
                'related', related_department_id, 'correlation', correlation_id, 'ip', host(ip_address), 'ua', user_agent,
                'old', old_value, 'new', new_value,
                'retention_days', extract(day FROM retain_until - created_at)::int) ORDER BY created_at, id), '[]')::text
            FROM (SELECT * FROM audit_logs WHERE {where} ORDER BY created_at, id) a;
            """);
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(element => element.Clone()).ToArray();
    }

    private static async Task<long> CountAsAsync(TestDatabase db, string actor)
        => (await ActionsAsAsync(db, actor)).Length;

    private static async Task<string[]> ActionsAsAsync(TestDatabase db, string actor)
    {
        await using var connection = new NpgsqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await Execute(connection, transaction, $"SELECT set_config('request.jwt.claim.sub', '{actor}', true); SET LOCAL ROLE authenticated;");
        var actions = new List<string>();
        await using (var command = new NpgsqlCommand("SELECT action FROM audit_logs ORDER BY action;", connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync()) actions.Add(reader.GetString(0));
        }
        await transaction.RollbackAsync();
        return actions.ToArray();
    }

    private static async Task Execute(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> Scalar<T>(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

/// <summary>P2-04: notification producers (migration 0010), own-only read API and client privileges.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class NotificationTests(PostgresFixture postgres)
{
    private static readonly Guid Task = TestDatabase.TaskId;

    private static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private static async Task<TestDatabase> PrepareAsync(PostgresFixture postgres)
    {
        var db = await postgres.CreateDatabaseAsync();
        await TaskLifecycleTests.PrepareAsync(db);
        // Owner created TEST-1 and is its assignee; Employee is a co-assignee (no internal-note access).
        await db.ExecuteAsync($$"""
            UPDATE tasks SET is_confidential = false;
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{Task}}', '{{TestDatabase.Employee}}', 'co_assignee');
            DELETE FROM notifications;
            """);
        return db;
    }

    private static Task<long> CountAsync(TestDatabase db, Guid user, string type)
        => db.ScalarAsync<long>($"SELECT count(*) FROM notifications WHERE user_id = '{user}' AND type = '{type}';");

    [PostgresFact]
    public async Task TaskEventsNotifyCreatorAndAssigneesButNeverTheActor()
    {
        await using var db = await PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");

        // Assignment: new task assigned to Employee by Admin.
        var created = await Body(await admin.PostAsJsonAsync("/api/tasks",
            TaskLifecycleTests.NewTask("Giao việc") with { AssigneeId = TestDatabase.Employee }));
        var newTask = created.GetProperty("id").GetGuid();
        Assert.Equal(1L, await db.ScalarAsync<long>(
            $"SELECT count(*) FROM notifications WHERE user_id = '{TestDatabase.Employee}' AND type = 'task_assigned' AND reference_id = '{newTask}' AND actor_id = '{TestDatabase.Admin}';"));
        Assert.Equal(0L, await db.ScalarAsync<long>($"SELECT count(*) FROM notifications WHERE user_id = '{TestDatabase.Admin}';"));

        // Status change on TEST-1 by Admin: creator/assignee Owner and co-assignee Employee, not Admin.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/tasks/{Task}/status", new { statusId = 2 })).StatusCode);
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Owner, "task_status_changed"));
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Employee, "task_status_changed"));
        Assert.Equal(0L, await CountAsync(db, TestDatabase.Admin, "task_status_changed"));

        // Public comment reaches both; an internal note only reaches Owner (co-assignee cannot read it).
        await Body(await admin.PostAsJsonAsync($"/api/tasks/{Task}/comments", new { content = "Công khai" }));
        await Body(await admin.PostAsJsonAsync($"/api/tasks/{Task}/comments", new { content = "Nội bộ", isInternal = true }));
        Assert.Equal(2L, await CountAsync(db, TestDatabase.Owner, "task_comment"));
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Employee, "task_comment"));
        Assert.Equal(0L, await CountAsync(db, TestDatabase.Admin, "task_comment"));

        // Mention still produces exactly one notification through the single writer.
        await Body(await admin.PostAsJsonAsync($"/api/tasks/{Task}/comments",
            new { content = "Nhờ xem", mentionedUserIds = new[] { TestDatabase.Owner, TestDatabase.Admin } }));
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Owner, "task_mention"));
        Assert.Equal(0L, await CountAsync(db, TestDatabase.Admin, "task_mention"));

        // Generic text only: no task title or comment body copied into a notification.
        Assert.Equal(0L, await db.ScalarAsync<long>(
            "SELECT count(*) FROM notifications WHERE content IS NOT NULL OR title LIKE '%Giao việc%' OR title LIKE '%Nội bộ%';"));
    }

    [PostgresFact]
    public async Task RolledBackChangeLeavesNoNotification_AndReplaceInOneTransactionIsDeduplicated()
    {
        await using var db = await PrepareAsync(postgres);
        await using (var connection = new NpgsqlConnection(db.ConnectionString))
        {
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            await new NpgsqlCommand($"INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{Task}', '{TestDatabase.Manager}', 'assignee');", connection, tx).ExecuteNonQueryAsync();
            await tx.RollbackAsync();
        }
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM notifications;"));

        // Delete + re-insert of the same assignment inside one transaction (assignment replace) = one row.
        await db.ExecuteAsync($$"""
            BEGIN;
            DELETE FROM task_assignments WHERE task_id = '{{Task}}' AND user_id = '{{TestDatabase.Employee}}';
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{Task}}', '{{TestDatabase.Employee}}', 'co_assignee');
            DELETE FROM task_assignments WHERE task_id = '{{Task}}' AND user_id = '{{TestDatabase.Employee}}';
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{Task}}', '{{TestDatabase.Employee}}', 'co_assignee');
            COMMIT;
            """);
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Employee, "task_assigned"));

        // Watchers and inactive users are not notified.
        await db.ExecuteAsync($$"""
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{Task}}', '{{TestDatabase.Manager}}', 'watcher');
            UPDATE profiles SET is_active = false WHERE id = '{{TestDatabase.Admin}}';
            INSERT INTO task_assignments(task_id, user_id, assignment_type) VALUES ('{{Task}}', '{{TestDatabase.Admin}}', 'co_assignee');
            """);
        Assert.Equal(0L, await db.ScalarAsync<long>($"SELECT count(*) FROM notifications WHERE user_id IN ('{TestDatabase.Manager}', '{TestDatabase.Admin}');"));
    }

    [PostgresFact]
    public async Task InterDepartmentRequestStatusOrOwnerChangeNotifiesRequesterAndOwnerExceptActor()
    {
        await using var db = await PrepareAsync(postgres);
        var request = await db.ScalarAsync<Guid>($$"""
            INSERT INTO inter_department_requests(code, type, title, description, due_date, requester_department_id, requester_user_id, target_department_id)
            VALUES ('REQ-N1', (enum_range(NULL::public.inter_request_type))[1], 'Phiếu', 'Mô tả', '2026-12-31', 1, '{{TestDatabase.Employee}}', 1)
            RETURNING id;
            """);
        // Manager takes ownership (actor = Manager): only the requester is told.
        await db.ExecuteAsync($$"""
            BEGIN;
            SELECT set_config('request.jwt.claim.sub', '{{TestDatabase.Manager}}', true);
            UPDATE inter_department_requests SET owner_id = '{{TestDatabase.Manager}}', status = 'processing' WHERE id = '{{request}}';
            COMMIT;
            """);
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Employee, "inter_request_updated"));
        Assert.Equal(0L, await CountAsync(db, TestDatabase.Manager, "inter_request_updated"));

        // Requester closes (actor = Employee): only the owner is told. A non-status update notifies nobody.
        await db.ExecuteAsync($$"""
            BEGIN;
            SELECT set_config('request.jwt.claim.sub', '{{TestDatabase.Employee}}', true);
            UPDATE inter_department_requests SET status = 'closed' WHERE id = '{{request}}';
            UPDATE inter_department_requests SET latest_message = 'chỉ đổi lời nhắn' WHERE id = '{{request}}';
            COMMIT;
            """);
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Manager, "inter_request_updated"));
        Assert.Equal(1L, await CountAsync(db, TestDatabase.Employee, "inter_request_updated"));
        Assert.Equal(request.ToString(), await db.ScalarAsync<string>(
            $"SELECT reference_id FROM notifications WHERE user_id = '{TestDatabase.Manager}' AND reference_type = 'inter_department_request';"));
    }

    [PostgresFact]
    public async Task ApiListsCountsAndMarksOnlyOwnVisibleNotifications()
    {
        await using var db = await PrepareAsync(postgres);
        await using var factory = new ApiFactory(db);
        using var admin = factory.CreateApiClient(TestDatabase.Admin, "admin");
        using var owner = factory.CreateApiClient(TestDatabase.Owner, "employee");
        using var employee = factory.CreateApiClient(TestDatabase.Employee, "employee");
        using var anonymous = factory.CreateApiClient();

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/tasks/{Task}/status", new { statusId = 2 })).StatusCode);
        var hidden = (await Body(await admin.PostAsJsonAsync($"/api/tasks/{Task}/comments", new { content = "Nội bộ", isInternal = true }))).GetProperty("id").GetGuid();
        // A legacy/forged row pointing at a comment the employee cannot read must stay invisible to them.
        await db.ExecuteAsync($"INSERT INTO notifications(user_id, type, title, reference_type, reference_id) VALUES ('{TestDatabase.Employee}', 'task_mention', 'x', 'task_comment', '{hidden}');");

        var ownerList = await Body(await owner.GetAsync("/api/notifications"));
        Assert.Equal(2, ownerList.GetProperty("totalItems").GetInt32());
        var status = ownerList.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("type").GetString() == "task_status_changed");
        Assert.Equal(Task, status.GetProperty("taskId").GetGuid());
        Assert.Equal("TEST-1", status.GetProperty("taskCode").GetString());
        Assert.Equal(TestDatabase.Admin, status.GetProperty("actorId").GetGuid());
        Assert.False(status.GetProperty("isRead").GetBoolean());
        Assert.Equal(2, (await Body(await owner.GetAsync("/api/notifications/unread-count"))).GetProperty("count").GetInt32());

        var employeeList = await Body(await employee.GetAsync("/api/notifications"));
        Assert.Equal(1, employeeList.GetProperty("totalItems").GetInt32());
        Assert.Equal(1, (await Body(await employee.GetAsync("/api/notifications/unread-count"))).GetProperty("count").GetInt32());
        var hiddenId = await db.ScalarAsync<Guid>($"SELECT id FROM notifications WHERE user_id = '{TestDatabase.Employee}' AND reference_id = '{hidden}';");
        Assert.Equal(HttpStatusCode.NotFound, (await employee.PostAsync($"/api/notifications/{hiddenId}/read", null)).StatusCode);

        // IDOR: Owner cannot read-mark Employee's notification; nothing changes.
        var employeeOwn = employeeList.GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/api/notifications/{employeeOwn}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/api/notifications/{Guid.NewGuid()}/read", null)).StatusCode);
        Assert.False(await db.ScalarAsync<bool>($"SELECT is_read FROM notifications WHERE id = '{employeeOwn}';"));

        // Own mark read is idempotent; read-all only touches own unread rows.
        var ownId = status.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/notifications/{ownId}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/notifications/{ownId}/read", null)).StatusCode);
        Assert.Equal(1, (await Body(await owner.GetAsync("/api/notifications/unread-count"))).GetProperty("count").GetInt32());
        Assert.Equal(1, (await Body(await owner.GetAsync("/api/notifications?unreadOnly=true"))).GetProperty("totalItems").GetInt32());
        Assert.Equal(1, (await Body(await owner.PostAsync("/api/notifications/read-all", null))).GetProperty("updated").GetInt32());
        Assert.Equal(0, (await Body(await owner.GetAsync("/api/notifications/unread-count"))).GetProperty("count").GetInt32());
        Assert.Equal(2L, await db.ScalarAsync<long>($"SELECT count(*) FROM notifications WHERE user_id = '{TestDatabase.Employee}' AND NOT is_read;"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/notifications/unread-count")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/api/notifications?pageSize=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/api/notifications?pageSize=51")).StatusCode);
    }

    [PostgresFact]
    public async Task AuthenticatedRoleCannotInsertOrRewriteNotifications()
    {
        await using var db = await PrepareAsync(postgres);
        var own = await db.ScalarAsync<Guid>($"INSERT INTO notifications(user_id, type, title) VALUES ('{TestDatabase.Employee}', 'task_assigned', 'x') RETURNING id;");

        var insert = await Assert.ThrowsAsync<PostgresException>(() => TaskLifecycleTests.AsUserScalarAsync<Guid>(db, TestDatabase.Employee,
            $"INSERT INTO notifications(user_id, type, title) VALUES ('{TestDatabase.Owner}', 'task_assigned', 'Giả mạo') RETURNING id;"));
        Assert.Equal("42501", insert.SqlState);
        var rewrite = await Assert.ThrowsAsync<PostgresException>(() => TaskLifecycleTests.AsUserScalarAsync<Guid>(db, TestDatabase.Employee,
            $"UPDATE notifications SET title = 'Đổi nội dung' WHERE id = '{own}' RETURNING id;"));
        Assert.Equal("42501", rewrite.SqlState);
        var emit = await Assert.ThrowsAsync<PostgresException>(() => TaskLifecycleTests.AsUserScalarAsync<int>(db, TestDatabase.Employee,
            $"SELECT 1 FROM (SELECT public.emit_notification('{TestDatabase.Owner}', 'task_assigned', 'x', NULL, NULL, 'k')) s;"));
        Assert.Equal("42501", emit.SqlState);

        // Own read state is still allowed for direct authenticated clients.
        Assert.Equal(own, await TaskLifecycleTests.AsUserScalarAsync<Guid>(db, TestDatabase.Employee,
            $"UPDATE notifications SET is_read = true, read_at = now() WHERE id = '{own}' RETURNING id;"));
    }
}

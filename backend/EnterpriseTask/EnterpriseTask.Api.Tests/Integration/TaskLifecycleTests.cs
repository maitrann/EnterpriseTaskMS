using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseTask.Application.Tasks;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TaskLifecycleTests(PostgresFixture postgres)
{
    internal static async Task PrepareAsync(TestDatabase db)
    {
        await db.ExecuteAsync($$"""
            INSERT INTO task_statuses(code,name,is_closed) VALUES ('new','Mới tạo',false),('assigned','Chờ tiếp nhận',false),
             ('in_progress','Đang xử lý',false),('pending_review','Chờ phê duyệt',false),('completed','Hoàn thành',false),
             ('closed','Đóng',true),('on_hold','Tạm dừng',false),('cancelled','Hủy',true),('overdue','Quá hạn',false);
            INSERT INTO task_priorities(code,name,level) VALUES ('low','Thấp',1),('medium','Trung bình',2),('high','Cao',3),('critical','Khẩn cấp',4);
            INSERT INTO permissions(code,name,module) VALUES ('task.create','Create','Task'),('task.update','Update','Task'),
             ('task.assign','Assign','Task'),('task.close','Close','Task'),('task.reopen','Reopen','Task');
            INSERT INTO role_permissions(role_id,permission_id) SELECT r.id,p.id FROM roles r CROSS JOIN permissions p
             WHERE r.code='admin' OR (r.code='employee' AND p.code IN ('task.create','task.update')) ON CONFLICT DO NOTHING;
            UPDATE tasks SET status_id=1, priority_id=2, task_type='internal', security_level='confidential', due_date='2026-12-31';
            INSERT INTO task_assignments(task_id,user_id,assignment_type) VALUES ('{{TestDatabase.TaskId}}','{{TestDatabase.Owner}}','assignee');
            {{TestDatabase.ClearAuditLogsSql}}
            """);
    }
    internal static CreateTaskRequest NewTask(string title) => new(title, "Mô tả", "internal", null, null, 1,
        TestDatabase.Admin, 2, new DateOnly(2026,10,21), new DateOnly(2026,12,31), 8,
        "internal", "normal", "internal", [], [], ["P1-04"]);
    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode(); using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); return doc.RootElement.Clone();
    }
    private static UpdateTaskRequest Edit(long revision) => new("Đã sửa",null,"internal",null,null,1,TestDatabase.Owner,
        1,2,null,new DateOnly(2026,12,31),0,8,0,"internal","normal","confidential",[],[],[],revision);

    [PostgresFact]
    public async Task ConcurrentCreatesAndDuplicatesHaveDistinctCodesAndCanonicalLocation()
    {
        await using var db = await postgres.CreateDatabaseAsync(); await PrepareAsync(db);
        await using var factory = new ApiFactory(db); using var client = factory.CreateApiClient(TestDatabase.Admin,"admin");
        var responses = await Task.WhenAll(Enumerable.Range(0,8).Select(i => client.PostAsJsonAsync("/api/tasks",NewTask($"Song song {i}"))));
        var codes = new HashSet<string>();
        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Created,response.StatusCode);
            var id=(await BodyAsync(response)).GetProperty("id").GetGuid();
            Assert.EndsWith($"/api/tasks/{id}",response.Headers.Location!.ToString());
            var read=await BodyAsync(await client.GetAsync($"/api/tasks/{id}"));
            Assert.True(codes.Add(read.GetProperty("code").GetString()!));
        }
        var copies = await Task.WhenAll(Enumerable.Range(0,4).Select(_ => client.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/duplicate",new DuplicateTaskRequest(null,true,true))));
        foreach (var copy in copies)
        {
            var id=(await BodyAsync(copy)).GetProperty("id").GetGuid();
            var read=await BodyAsync(await client.GetAsync($"/api/tasks/{id}")); Assert.True(codes.Add(read.GetProperty("code").GetString()!));
        }
        Assert.Equal(12,codes.Count);
    }

    [PostgresFact]
    public async Task DuplicateResetsChecklistAndExcludesFilesCommentsHistory_ButPreservesSecurity()
    {
        await using var db=await postgres.CreateDatabaseAsync();await PrepareAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO subtasks(task_id,title,assignee_id,status,progress,done) VALUES ('{{TestDatabase.TaskId}}','Checklist','{{TestDatabase.Owner}}','done',100,true);
            INSERT INTO task_comments(task_id,user_id,content) VALUES ('{{TestDatabase.TaskId}}','{{TestDatabase.Owner}}','Do not copy');
            INSERT INTO attachments(task_id,file_name,file_url) VALUES ('{{TestDatabase.TaskId}}','file.pdf','private://file');
            """);
        await using var factory=new ApiFactory(db);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var response=await admin.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/duplicate",new DuplicateTaskRequest(null,true,true));
        var id=(await BodyAsync(response)).GetProperty("id").GetGuid();
        var task=await BodyAsync(await admin.GetAsync($"/api/tasks/{id}"));
        Assert.Equal(1,task.GetProperty("statusId").GetInt32());Assert.Equal(0,task.GetProperty("progress").GetInt32());
        Assert.Equal(JsonValueKind.Null,task.GetProperty("assigneeId").ValueKind);
        var subtask=Assert.Single(task.GetProperty("subtasks").EnumerateArray());
        Assert.False(subtask.GetProperty("done").GetBoolean());Assert.Equal(0,subtask.GetProperty("progress").GetInt32());
        Assert.Equal("todo",subtask.GetProperty("status").GetString());Assert.Equal(JsonValueKind.Null,subtask.GetProperty("assigneeId").ValueKind);
        Assert.Equal(0,task.GetProperty("attachmentNames").GetArrayLength());Assert.Equal(0,task.GetProperty("processingNotes").GetArrayLength());
        Assert.True(await db.ScalarAsync<bool>($"SELECT is_confidential FROM tasks WHERE id='{id}';"));
        using var manager=factory.CreateApiClient(TestDatabase.Manager,"manager");
        Assert.Equal(HttpStatusCode.NotFound,(await manager.GetAsync($"/api/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/duplicate",new DuplicateTaskRequest(null,false,false))).StatusCode);
    }

    [PostgresFact]
    public async Task ArchiveIsAuthorizedAuditedRetainedAndConcealedIncludingThroughRls()
    {
        await using var db=await postgres.CreateDatabaseAsync();await PrepareAsync(db);
        await using var factory=new ApiFactory(db);using var employee=factory.CreateApiClient(TestDatabase.Owner);
        Assert.Equal(HttpStatusCode.Forbidden,(await employee.PostAsync($"/api/tasks/{TestDatabase.TaskId}/archive",null)).StatusCode);
        using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        Assert.Equal(HttpStatusCode.NoContent,(await admin.PostAsync($"/api/tasks/{TestDatabase.TaskId}/archive",null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await admin.GetAsync($"/api/tasks/{TestDatabase.TaskId}")).StatusCode);
        Assert.Equal(1L,await db.ScalarAsync<long>("SELECT count(*) FROM tasks WHERE archived_at IS NOT NULL;"));
        Assert.Equal(TestDatabase.Admin,await db.ScalarAsync<Guid>("SELECT actor_id FROM audit_logs WHERE action='task.archived';"));
        Assert.Equal(HttpStatusCode.NotFound,(await admin.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/comments",new{content="Denied"})).StatusCode);
        Assert.Equal(0L,await AsUserScalarAsync<long>(db,TestDatabase.Admin,"SELECT count(*) FROM tasks;"));
    }

    [PostgresFact]
    public async Task StaleRevisionAndParentCyclesConflict_ClosedContentRequiresReopen()
    {
        await using var db=await postgres.CreateDatabaseAsync();await PrepareAsync(db);
        await using var factory=new ApiFactory(db);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var revision=await db.ScalarAsync<long>("SELECT revision FROM tasks;");
        Assert.Equal(HttpStatusCode.NoContent,(await admin.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}",Edit(revision))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}",Edit(revision))).StatusCode);
        var child=(await BodyAsync(await admin.PostAsJsonAsync("/api/tasks",NewTask("Con") with {ParentTaskId=TestDatabase.TaskId}))).GetProperty("id").GetGuid();
        revision=await db.ScalarAsync<long>($"SELECT revision FROM tasks WHERE id='{TestDatabase.TaskId}';");
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}",Edit(revision) with {ParentTaskId=child})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PostAsync($"/api/tasks/{TestDatabase.TaskId}/archive",null)).StatusCode);
        foreach(var next in new[]{2,3,5,6})
        {
            Assert.Equal(HttpStatusCode.NoContent,(await admin.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/status",new{statusId=next})).StatusCode);
            if (next is 5 or 6)
                Assert.True(await db.ScalarAsync<bool>($"SELECT completed_at IS NOT NULL FROM tasks WHERE id='{TestDatabase.TaskId}';"));
            if (next is 6)
                Assert.True(await db.ScalarAsync<bool>($"SELECT closed_at IS NOT NULL FROM tasks WHERE id='{TestDatabase.TaskId}';"));
        }
        revision=await db.ScalarAsync<long>($"SELECT revision FROM tasks WHERE id='{TestDatabase.TaskId}';");
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PutAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}",Edit(revision) with{StatusId=6})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await admin.PostAsJsonAsync($"/api/tasks/{TestDatabase.TaskId}/status",new{statusId=3})).StatusCode);
        Assert.True(await db.ScalarAsync<bool>($"SELECT closed_at IS NULL FROM tasks WHERE id='{TestDatabase.TaskId}';"));

        var unassigned=(await BodyAsync(await admin.PostAsJsonAsync("/api/tasks",NewTask("Chưa phân công") with {AssigneeId=null}))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PostAsJsonAsync($"/api/tasks/{unassigned}/status",new{statusId=2})).StatusCode);
        revision=await db.ScalarAsync<long>($"SELECT revision FROM tasks WHERE id='{unassigned}';");
        Assert.Equal(HttpStatusCode.NoContent,(await admin.PutAsJsonAsync($"/api/tasks/{unassigned}",Edit(revision) with{StatusId=2})).StatusCode);
        revision=await db.ScalarAsync<long>($"SELECT revision FROM tasks WHERE id='{unassigned}';");
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PutAsJsonAsync($"/api/tasks/{unassigned}",Edit(revision) with{StatusId=2,AssigneeId=null})).StatusCode);
        Assert.Equal(1L,await db.ScalarAsync<long>($"SELECT count(*) FROM task_assignments WHERE task_id='{unassigned}' AND assignment_type='assignee';"));
    }

    [PostgresFact]
    public async Task ActualAuthenticatedRoleRlsDeniesConfidentialAndSpoofedWrites_TriggersValidateAndAuditActor()
    {
        await using var db=await postgres.CreateDatabaseAsync();await PrepareAsync(db);
        Assert.Equal(0L,await AsUserScalarAsync<long>(db,TestDatabase.Employee,"SELECT count(*) FROM tasks;"));
        Assert.Equal(0L,await AsUserScalarAsync<long>(db,TestDatabase.Manager,"SELECT count(*) FROM tasks;"));
        Assert.Equal(1L,await AsUserScalarAsync<long>(db,TestDatabase.Owner,"SELECT count(*) FROM tasks;"));
        var denied=await Assert.ThrowsAsync<PostgresException>(()=>AsUserScalarAsync<Guid>(db,TestDatabase.Employee,
            $"INSERT INTO tasks(code,title,created_by) VALUES ('SPOOF','Denied','{TestDatabase.Owner}') RETURNING id;"));
        Assert.Equal("42501",denied.SqlState);
        await using var factory=new ApiFactory(db);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var id=(await BodyAsync(await admin.PostAsJsonAsync("/api/tasks",NewTask("Audit actor")))).GetProperty("id").GetGuid();
        Assert.Equal(TestDatabase.Admin,await db.ScalarAsync<Guid>($"SELECT actor_id FROM audit_logs WHERE action='task.created' AND entity_id='{id}';"));
        await Assert.ThrowsAsync<PostgresException>(()=>AsUserScalarAsync<Guid>(db,TestDatabase.Admin,
            $"UPDATE tasks SET status_id=2,due_date=NULL WHERE id='{id}' RETURNING id;"));
        Assert.True(await db.ScalarAsync<bool>($"SELECT due_date IS NOT NULL AND status_id=1 FROM tasks WHERE id='{id}';"));
        await Assert.ThrowsAsync<PostgresException>(()=>AsUserScalarAsync<Guid>(db,TestDatabase.Admin,$"DELETE FROM tasks WHERE id='{id}' RETURNING id;"));
    }

    internal static async Task<T> AsUserScalarAsync<T>(TestDatabase db,Guid actor,string sql)
    {
        await using var connection=new NpgsqlConnection(db.ConnectionString);await connection.OpenAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        await using var context=new NpgsqlCommand("SET LOCAL ROLE authenticated; SELECT set_config('request.jwt.claim.sub',@actor,true);",connection,transaction);
        context.Parameters.AddWithValue("actor",actor.ToString());await context.ExecuteNonQueryAsync();
        await using var command=new NpgsqlCommand(sql,connection,transaction);var result=(T)(await command.ExecuteScalarAsync())!;
        await transaction.RollbackAsync();return result;
    }
}

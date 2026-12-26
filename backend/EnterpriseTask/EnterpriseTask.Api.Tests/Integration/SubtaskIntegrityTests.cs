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
[Trait("Category","Integration")]
public sealed class SubtaskIntegrityTests(PostgresFixture postgres)
{
    private static string Url(Guid? task=null) => $"/api/tasks/{task??TestDatabase.TaskId}";
    private static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());return json.RootElement.Clone();
    }
    private static Task<JsonElement> Read(HttpClient client,Guid? task=null) => ReadCore(client,Url(task));
    private static async Task<JsonElement> ReadCore(HttpClient client,string url) => await Body(await client.GetAsync(url));
    private static async Task<Guid> Add(HttpClient client,int progress=0,Guid? task=null) =>
        (await Body(await client.PostAsJsonAsync(Url(task)+"/subtasks",new {title="Nhiệm vụ con có dấu",progress}))).GetProperty("id").GetGuid();
    private static long Revision(JsonElement task) => task.GetProperty("revision").GetInt64();
    private static UpdateTaskRequest Edit(long revision,int progress,DateOnly? due=null) => new("Task có nhiệm vụ con",null,"internal",null,null,1,TestDatabase.Owner,
        1,2,null,due??new DateOnly(2026,12,31),progress,8,0,"internal","normal","confidential",[],[],[],revision);

    [PostgresFact]
    public async Task CrudDerivesMeanOncePerStatement_NormalizesCompletionAndOnlySuggestsReview()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await using var factory=new ApiFactory(db);using var client=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var revision=Revision(await Read(client));var first=await Add(client);var task=await Read(client);
        Assert.Equal(revision+1,Revision(task));Assert.Equal(0,task.GetProperty("progress").GetInt32());
        var second=await Add(client,100);task=await Read(client);
        Assert.Equal(50,task.GetProperty("progress").GetInt32());Assert.False(task.GetProperty("parentCompletionSuggested").GetBoolean());
        revision=Revision(task);
        Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url()+$"/subtasks/{first}",new{done=true})).StatusCode);
        task=await Read(client);Assert.Equal(100,task.GetProperty("progress").GetInt32());Assert.True(task.GetProperty("parentCompletionSuggested").GetBoolean());
        Assert.Equal(1,task.GetProperty("statusId").GetInt32());Assert.Equal(revision+1,Revision(task));
        Assert.True(await db.ScalarAsync<bool>("SELECT bool_and(done AND progress=100 AND status='done' AND completed_at IS NOT NULL) FROM subtasks;"));
        Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url()+$"/subtasks/{first}",new{done=false})).StatusCode);
        Assert.Equal(50,(await Read(client)).GetProperty("progress").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent,(await client.DeleteAsync(Url()+$"/subtasks/{second}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await client.DeleteAsync(Url()+$"/subtasks/{first}")).StatusCode);
        task=await Read(client);Assert.Equal(0,task.GetProperty("progress").GetInt32());Assert.False(task.GetProperty("parentCompletionSuggested").GetBoolean());
        Assert.Equal(TestDatabase.Admin,await db.ScalarAsync<Guid>("SELECT actor_id FROM audit_logs WHERE action='subtask.insert' LIMIT 1;"));
        var activities=await ReadCore(client,Url().Replace($"/{TestDatabase.TaskId}","/activities")+$"?taskId={TestDatabase.TaskId}");
        Assert.Contains(activities.EnumerateArray(),a=>a.GetProperty("actionType").GetString()=="subtask_insert");
    }

    [PostgresFact]
    public async Task ManualModeRetainsProgress_ReenableDerivesImmediately_AndManualWritesCannotDriftAutoMode()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await using var factory=new ApiFactory(db);using var client=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var id=await Add(client,50);var task=await Read(client);
        Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url()+"/progress-mode",new{autoSync=false,expectedRevision=Revision(task)})).StatusCode);
        task=await Read(client);Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url(),Edit(Revision(task),37))).StatusCode);
        await client.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{progress=100});task=await Read(client);
        Assert.Equal(37,task.GetProperty("progress").GetInt32());Assert.True(task.GetProperty("parentCompletionSuggested").GetBoolean());
        var revision=Revision(task);
        Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url()+"/progress-mode",new{autoSync=true,expectedRevision=revision})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PutAsJsonAsync(Url()+"/progress-mode",new{autoSync=false,expectedRevision=revision})).StatusCode);
        task=await Read(client);Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url(),Edit(Revision(task),12))).StatusCode);
        Assert.Equal(100,(await Read(client)).GetProperty("progress").GetInt32());
        await client.DeleteAsync(Url()+$"/subtasks/{id}");Assert.Equal(0,(await Read(client)).GetProperty("progress").GetInt32());
    }

    [PostgresFact]
    public async Task DueScopeAssignmentAndClearingRulesAreEnforcedWithout500s()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO task_assignments(task_id,user_id,assignment_type) VALUES ('{{TestDatabase.TaskId}}','{{TestDatabase.Employee}}','co_assignee');
            INSERT INTO departments(company_id,code,name) VALUES (1,'OTHER','Phòng khác');
            UPDATE profiles SET department_id=2 WHERE id='{{TestDatabase.Manager}}';
            """);
        await using var factory=new ApiFactory(db);using var employee=factory.CreateApiClient(TestDatabase.Employee,"employee");using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        Assert.Equal(HttpStatusCode.Conflict,(await employee.PostAsJsonAsync(Url()+"/subtasks",new{title="Quá hạn",dueDate="2027-01-01"})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employee.PostAsJsonAsync(Url()+"/subtasks",new{title="Không có quyền phân công",assigneeId=TestDatabase.Owner})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await employee.PostAsJsonAsync(Url()+"/subtasks",new{title="Ngoài phạm vi",assigneeId=TestDatabase.Manager})).StatusCode);
        var id=(await Body(await employee.PostAsJsonAsync(Url()+"/subtasks",new{title="Tự xử lý",assigneeId=TestDatabase.Employee,dueDate="2026-12-30"}))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent,(await employee.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{clearAssignee=true,clearDueDate=true})).StatusCode);
        Assert.True(await db.ScalarAsync<bool>($"SELECT assignee_id IS NULL AND due_date IS NULL FROM subtasks WHERE id='{id}';"));
        await db.ExecuteAsync($"UPDATE profiles SET is_active=false WHERE id='{TestDatabase.Manager}';");
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{assigneeId=TestDatabase.Manager})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{done=true,progress=50})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{title="  "})).StatusCode);
        await admin.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{dueDate="2026-12-30"});
        var task=await Read(employee);
        // A participant may not move the deadline at all; the creator may, but not before a checklist deadline.
        Assert.Equal(HttpStatusCode.Forbidden,(await employee.PutAsJsonAsync(Url(),Edit(Revision(task),0,new(2026,12,1)) with{AssigneeId=TestDatabase.Owner,CollaboratorIds=[TestDatabase.Employee]})).StatusCode);
        using var creator=factory.CreateApiClient(TestDatabase.Owner,"employee");
        Assert.Equal(HttpStatusCode.Conflict,(await creator.PutAsJsonAsync(Url(),Edit(Revision(task),0,new(2026,12,1)) with{AssigneeId=TestDatabase.Owner,CollaboratorIds=[TestDatabase.Employee]})).StatusCode);
        await db.ExecuteAsync("INSERT INTO permissions(code,name,module) VALUES ('task.override_subtask_due_date','Override','Task'); INSERT INTO role_permissions(role_id,permission_id) SELECT r.id,p.id FROM roles r CROSS JOIN permissions p WHERE r.code='employee' AND p.code='task.override_subtask_due_date';");
        Assert.Equal(HttpStatusCode.OK,(await employee.PostAsJsonAsync(Url()+"/subtasks",new{title="Có quyền ngoại lệ",dueDate="2027-01-01"})).StatusCode);
    }

    [PostgresFact]
    public async Task ConcurrentApiAndAuthenticatedSqlWritesRemainConsistent_AndBulkUpdatesTouchParentOnce()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await using var factory=new ApiFactory(db);using var client=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var ids=new List<Guid>();for(var i=0;i<8;i++)ids.Add(await Add(client));
        var revision=Revision(await Read(client));
        var readDuringWrites=Task.Run(async () => {
            for(var i=0;i<12;i++) {
                var snapshot=await Read(client);
                var mean=(int)Math.Round(snapshot.GetProperty("subtasks").EnumerateArray().Average(s=>s.GetProperty("progress").GetInt32()),MidpointRounding.AwayFromZero);
                Assert.Equal(mean,snapshot.GetProperty("progress").GetInt32());
            }
        });
        var responses=await Task.WhenAll(ids.Select((id,i)=>client.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{progress=(i+1)*10})));
        await readDuringWrites;
        Assert.All(responses,r=>Assert.Equal(HttpStatusCode.NoContent,r.StatusCode));
        var task=await Read(client);Assert.Equal(45,task.GetProperty("progress").GetInt32());Assert.Equal(revision+8,Revision(task));
        await using var connection=new NpgsqlConnection(db.ConnectionString);await connection.OpenAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        await using var command=new NpgsqlCommand($"SET LOCAL ROLE authenticated; SELECT set_config('request.jwt.claim.sub','{TestDatabase.Admin}',true); UPDATE subtasks SET progress=100 WHERE task_id='{TestDatabase.TaskId}';",connection,transaction);
        await command.ExecuteNonQueryAsync();await transaction.CommitAsync();
        task=await Read(client);Assert.Equal(100,task.GetProperty("progress").GetInt32());Assert.Equal(revision+9,Revision(task));
        Assert.True(task.GetProperty("parentCompletionSuggested").GetBoolean());
        await db.ExecuteAsync($"UPDATE tasks SET progress=3 WHERE id='{TestDatabase.TaskId}';");
        Assert.Equal(100,(await Read(client)).GetProperty("progress").GetInt32());
    }

    [PostgresFact]
    public async Task LateParentFailureRollsBackChildParentAndActivityTogether()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        var revision=await db.ScalarAsync<long>("SELECT revision FROM tasks;");
        await db.ExecuteAsync("CREATE FUNCTION fail_parent() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected parent failure'; END $$; CREATE TRIGGER z_fail_parent AFTER UPDATE ON tasks FOR EACH ROW EXECUTE FUNCTION fail_parent();");
        await using var context=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var commands=new PostgresTaskCommands(context,new PostgresTaskAccessReader(context));
        await Assert.ThrowsAsync<PostgresException>(()=>commands.CreateSubTaskAsync(TestDatabase.Admin,TestDatabase.TaskId,new("Rollback",null,null,50),default));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM subtasks;"));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM task_activities;"));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs;"));
        Assert.Equal(revision,await db.ScalarAsync<long>("SELECT revision FROM tasks;"));
        await db.ExecuteAsync("DROP TRIGGER z_fail_parent ON tasks;");
        Assert.Equal(TaskCommandResult.Success,(await commands.CreateSubTaskAsync(TestDatabase.Admin,TestDatabase.TaskId,new("Retry",null,null,50),default)).Result);
    }

    [PostgresFact]
    public async Task WrongParentDenied_ClosedOrArchivedChecklistCannotMutate()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await using var factory=new ApiFactory(db);using var client=factory.CreateApiClient(TestDatabase.Admin,"admin");using var employee=factory.CreateApiClient(TestDatabase.Employee,"employee");
        var id=await Add(client,50);
        Assert.Equal(HttpStatusCode.Forbidden,(await employee.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{progress=100})).StatusCode);
        var other=(await Body(await client.PostAsJsonAsync("/api/tasks",TaskLifecycleTests.NewTask("Task khác")))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound,(await client.DeleteAsync(Url(other)+$"/subtasks/{id}")).StatusCode);
        foreach(var next in new[]{2,3,5,6})await client.PostAsJsonAsync(Url()+"/status",new{statusId=next});
        Assert.Equal(HttpStatusCode.Conflict,(await client.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{progress=100})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await client.DeleteAsync(Url()+$"/subtasks/{id}")).StatusCode);
        await client.PostAsJsonAsync(Url()+"/status",new{statusId=3});
        Assert.Equal(HttpStatusCode.NoContent,(await client.PutAsJsonAsync(Url()+$"/subtasks/{id}",new{progress=100})).StatusCode);
        await client.PostAsync(Url()+"/archive",null);
        Assert.Equal(HttpStatusCode.NotFound,(await client.PostAsJsonAsync(Url()+"/subtasks",new{title="Archived"})).StatusCode);
    }

    [PostgresFact]
    public async Task MigrationBackfillsLegacyClosedRowsAtomicallyAndRestoresValidationGuards()
    {
        await using var db=await postgres.CreateDatabaseAsync(includeSubtaskIntegrity:false);await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
            INSERT INTO subtasks(task_id,title,progress,done) VALUES ('{{TestDatabase.TaskId}}','Legacy',50,true);
            SELECT set_config('request.jwt.claim.sub','{{TestDatabase.Admin}}',false);
            UPDATE tasks SET status_id=6,closed_at=now();
            CREATE FUNCTION fail_backfill() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'backfill failure'; END $$;
            CREATE TRIGGER z_fail_backfill AFTER UPDATE ON tasks FOR EACH ROW EXECUTE FUNCTION fail_backfill();
            """);
        await db.ExecuteAsync("CREATE TABLE schema_migrations(version text PRIMARY KEY,name text NOT NULL,checksum text NOT NULL,applied_at timestamptz NOT NULL DEFAULT now()); INSERT INTO schema_migrations(version,name,checksum) VALUES ('0001','baseline','fixture'),('0002','refresh','fixture'),('0005','lifecycle','fixture');");
        await using var context=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var migrator=new PostgresDatabaseMigrator(context,DatabaseConnectionOptions.From(db.ConnectionString));
        await Assert.ThrowsAsync<PostgresException>(()=>migrator.ApplyAsync(default));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM schema_migrations WHERE version='0006';"));
        Assert.True(await db.ScalarAsync<bool>("SELECT tgenabled='O' FROM pg_trigger WHERE tgname='trg_tasks_validate_status_rules';"));
        Assert.Equal(50,await db.ScalarAsync<int>("SELECT progress::int FROM subtasks;"));
        await db.ExecuteAsync("DROP TRIGGER z_fail_backfill ON tasks;");
        await migrator.ApplyAsync(default);
        Assert.Empty((await migrator.GetStatusAsync(default)).PendingMigrations);
        Assert.True(await db.ScalarAsync<bool>("SELECT progress=100 AND NOT parent_completion_suggested AND status_id=6 FROM tasks;"));
        Assert.True(await db.ScalarAsync<bool>("SELECT progress=100 AND done AND status='done' AND completed_at IS NOT NULL FROM subtasks;"));
        Assert.Equal(2L,await db.ScalarAsync<long>("SELECT count(*) FROM pg_trigger WHERE tgname IN ('trg_tasks_validate_status_rules','trg_subtasks_validate_due_date') AND tgenabled='O';"));
    }
}

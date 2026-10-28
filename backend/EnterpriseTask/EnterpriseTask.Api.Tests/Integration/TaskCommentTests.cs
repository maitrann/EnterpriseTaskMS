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
public sealed class TaskCommentTests(PostgresFixture postgres)
{
    private static readonly Guid Director=Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static string Url(Guid? task=null)=>$"/api/tasks/{task??TestDatabase.TaskId}/comments";
    private static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());return json.RootElement.Clone();
    }
    private static Task<JsonElement> Page(HttpClient client,string suffix="")=>Read(client,Url()+suffix);
    private static async Task<JsonElement> Read(HttpClient client,string url)=>await Body(await client.GetAsync(url));
    private static async Task Prepare(TestDatabase db)
    {
        await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($$"""
          UPDATE tasks SET is_confidential=false;
          INSERT INTO task_assignments(task_id,user_id,assignment_type) VALUES ('{{TestDatabase.TaskId}}','{{TestDatabase.Employee}}','watcher');
          INSERT INTO roles(code,name) VALUES ('director','Director');
          INSERT INTO auth.users(id) VALUES ('{{Director}}');
          UPDATE profiles SET full_name='Giám đốc',department_id=1 WHERE id='{{Director}}';
          INSERT INTO user_roles(user_id,role_id) SELECT '{{Director}}',id FROM roles WHERE code='director';
          INSERT INTO role_permissions(role_id,permission_id) SELECT r.id,p.id FROM roles r CROSS JOIN permissions p WHERE r.code='director' AND p.code='comment.create';
          """);
    }

    [PostgresFact]
    public async Task InternalVisibilityIsConsistentAcrossPagedCommentsLegacyTaskReadsTimelineAndRls()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);
        await using var factory=new ApiFactory(db);
        using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        using var viewer=factory.CreateApiClient(TestDatabase.Employee,"employee");
        var internalComment=await Body(await admin.PostAsJsonAsync(Url(),new {content="Bí mật nội bộ",isInternal=true}));
        var publicComment=await Body(await admin.PostAsJsonAsync(Url(),new {content="Công khai trong công việc"}));
        Assert.Equal("Bí mật nội bộ",internalComment.GetProperty("content").GetString());
        foreach(var actor in new[]{(TestDatabase.Admin,"admin"),(Director,"director"),(TestDatabase.Manager,"manager"),(TestDatabase.Owner,"employee")})
        {
            using var client=factory.CreateApiClient(actor.Item1,actor.Item2);
            var page=await Page(client);Assert.Equal(2,page.GetProperty("total").GetInt32());Assert.True(page.GetProperty("canWriteInternal").GetBoolean());
        }
        var visible=await Page(viewer);Assert.Equal(1,visible.GetProperty("total").GetInt32());Assert.False(visible.GetProperty("canWriteInternal").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden,(await viewer.PostAsJsonAsync(Url(),new {content="Không được",isInternal=true})).StatusCode);
        foreach(var path in new[]{"/api/tasks",$"/api/tasks/{TestDatabase.TaskId}",$"/api/tasks/activities?taskId={TestDatabase.TaskId}"})
        {
            var text=await viewer.GetStringAsync(path);Assert.DoesNotContain("Bí mật nội bộ",text);Assert.DoesNotContain(internalComment.GetProperty("id").GetString()!,text);
        }
        Assert.Single((await Read(viewer,$"/api/tasks/activities?taskId={TestDatabase.TaskId}")).EnumerateArray());
        Assert.Equal(1L,await db.ScalarAsync<long>($"BEGIN; SET LOCAL ROLE authenticated; SET LOCAL request.jwt.claim.sub='{TestDatabase.Employee}'; SELECT count(*) FROM task_comments;"));
        Assert.Equal(2L,await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action='task.comment_created';"));
        Assert.Equal(2L,await db.ScalarAsync<long>("SELECT count(*) FROM task_activities WHERE action_type='comment_created';"));
        Assert.False(await db.ScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM audit_logs WHERE action='task.comment_created' AND new_value::text LIKE '%Bí mật%');"));
    }

    [PostgresFact]
    public async Task PagingFiltersVisibilityBeforeCountAndLimit_AndConcealsInaccessibleTasks()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);
        await using var factory=new ApiFactory(db);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");using var viewer=factory.CreateApiClient(TestDatabase.Employee,"employee");
        for(var i=0;i<6;i++)await Body(await admin.PostAsJsonAsync(Url(),new {content="Comment "+i,isInternal=i%2==0}));
        var ids=new HashSet<Guid>();
        for(var page=1;page<=3;page++) {
            var data=await Page(viewer,$"?page={page}&pageSize=1");Assert.Equal(3,data.GetProperty("total").GetInt32());
            var row=Assert.Single(data.GetProperty("items").EnumerateArray());Assert.False(row.GetProperty("isInternal").GetBoolean());Assert.True(ids.Add(row.GetProperty("id").GetGuid()));
        }
        Assert.Empty((await Page(viewer,"?page=4&pageSize=1")).GetProperty("items").EnumerateArray());
        foreach(var suffix in new[]{"?page=0","?pageSize=101","?pageSize=0"})Assert.Equal(HttpStatusCode.BadRequest,(await viewer.GetAsync(Url()+suffix)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await viewer.GetAsync(Url(Guid.NewGuid()))).StatusCode);
        await db.ExecuteAsync("UPDATE tasks SET is_confidential=true;");
        // A watcher still sees this task; removing the relationship revokes task access.
        await db.ExecuteAsync($"DELETE FROM task_assignments WHERE user_id='{TestDatabase.Employee}';");
        Assert.Equal(HttpStatusCode.NotFound,(await viewer.GetAsync(Url())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await viewer.PostAsJsonAsync(Url(),new {content="IDOR"})).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await viewer.GetAsync(Url()+"/mention-candidates")).StatusCode);
        using var anonymous=factory.CreateClient();Assert.Equal(HttpStatusCode.Unauthorized,(await anonymous.GetAsync(Url())).StatusCode);
    }

    [PostgresFact]
    public async Task UpgradePreservesLegacyVisibilityAndContent_AndProductionMigratorIsAtomicAndRepeatable()
    {
        await using var db=await postgres.CreateDatabaseAsync(includeComments:false);await Prepare(db);
        await db.ExecuteAsync($$"""
          INSERT INTO task_comments(task_id,user_id,content,is_internal) VALUES ('{{TestDatabase.TaskId}}','{{TestDatabase.Owner}}','Legacy private',true),('{{TestDatabase.TaskId}}','{{TestDatabase.Owner}}','Legacy public',false);
          CREATE TABLE schema_migrations(version text PRIMARY KEY,name text NOT NULL,checksum text NOT NULL,applied_at timestamptz NOT NULL DEFAULT now());
          INSERT INTO schema_migrations(version,name,checksum) VALUES ('0001','baseline','fixture'),('0002','refresh','fixture'),('0005','lifecycle','fixture'),('0006','subtasks','fixture');
          -- Inject a DDL collision late in migration 0007 to verify no partially installed schema/ledger.
          CREATE FUNCTION public.emit_comment_mention() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$;
          """);
        await using var context=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var migrator=new PostgresDatabaseMigrator(context,DatabaseConnectionOptions.From(db.ConnectionString));
        await Assert.ThrowsAsync<PostgresException>(()=>migrator.ApplyAsync(default));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.columns WHERE table_name='task_comments' AND column_name='parent_comment_id';"));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM schema_migrations WHERE version='0007';"));
        await db.ExecuteAsync("DROP FUNCTION public.emit_comment_mention();");
        await migrator.ApplyAsync(default);await migrator.ApplyAsync(default);
        Assert.Empty((await migrator.GetStatusAsync(default)).PendingMigrations);
        Assert.Equal(2L,await db.ScalarAsync<long>("SELECT count(*) FROM task_comments;"));
        await using var factory=new ApiFactory(db);using var viewer=factory.CreateApiClient(TestDatabase.Employee,"employee");
        Assert.Equal(1,(await Page(viewer)).GetProperty("total").GetInt32());
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM task_activities WHERE action_type='comment_created';")); // no synthetic backfill events
    }
    [PostgresFact]
    public async Task EmptyDatabaseInstallsInitialNonVectorSchemaAndForwardMigrationsWithoutReset()
    {
        await using var db=await postgres.CreateDatabaseAsync(initializeSchema:false);
        // Run the complete initial SQL including seed/RLS/triggers; only the unavailable
        // pgvector extension/column type is shimmed. No destructive reset is used.
        await db.ExecuteAsync("CREATE SCHEMA auth; CREATE SCHEMA extensions; CREATE TABLE auth.users(id uuid PRIMARY KEY,email text,raw_user_meta_data jsonb); CREATE FUNCTION auth.uid() RETURNS uuid LANGUAGE sql STABLE AS $$ SELECT nullif(current_setting('request.jwt.claim.sub',true),'')::uuid $$; DO $$ BEGIN CREATE ROLE authenticated NOLOGIN; EXCEPTION WHEN duplicate_object THEN NULL; END $$;");
        var initial=TestDatabase.ReadMigration("0001_initial_schema.sql")
            .Replace("CREATE EXTENSION IF NOT EXISTS vector WITH SCHEMA extensions;", "-- pgvector is not part of this test runtime")
            .Replace("extensions.vector(1536)","real[]");
        await db.ExecuteAsync(initial);
        await using var context=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var migrator=new PostgresDatabaseMigrator(context,DatabaseConnectionOptions.From(db.ConnectionString));
        await migrator.ApplyAsync(default);
        Assert.Empty((await migrator.GetStatusAsync(default)).PendingMigrations);
        Assert.Equal("0007",await db.ScalarAsync<string>("SELECT max(version) FROM schema_migrations;"));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM task_comments;"));
        Assert.Equal(1L,await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.columns WHERE table_name='task_comments' AND column_name='parent_comment_id';"));
        Assert.Equal(5L,await db.ScalarAsync<long>("SELECT count(*) FROM roles;"));
    }

    [PostgresFact]
    public async Task PrimaryAssigneeSeesInternalButCoAssigneeAndWatcherDoNot_AndManagerNeedsDepartmentScope()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);
        await using var factory=new ApiFactory(db);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");using var employee=factory.CreateApiClient(TestDatabase.Employee,"employee");using var manager=factory.CreateApiClient(TestDatabase.Manager,"manager");
        await Body(await admin.PostAsJsonAsync(Url(),new {content="Internal",isInternal=true}));
        foreach(var type in new[]{"assignee","co_assignee","watcher"}) {
            await db.ExecuteAsync($"UPDATE task_assignments SET assignment_type='{type}' WHERE user_id='{TestDatabase.Employee}';");
            var page=await Page(employee);Assert.Equal(type=="assignee"?1:0,page.GetProperty("total").GetInt32());
            Assert.Equal(type=="assignee",page.GetProperty("canWriteInternal").GetBoolean());
        }
        await db.ExecuteAsync($"INSERT INTO departments(company_id,code,name) VALUES(1,'OTHER','Phòng khác'); UPDATE tasks SET department_id=2;");
        Assert.Equal(HttpStatusCode.NotFound,(await manager.GetAsync(Url())).StatusCode);
        await db.ExecuteAsync($"INSERT INTO user_department_scopes(user_id,department_id) VALUES('{TestDatabase.Manager}',2);");
        Assert.Equal(1,(await Page(manager)).GetProperty("total").GetInt32());
        await db.ExecuteAsync($"INSERT INTO roles(code,name) VALUES('watcher','Watcher'); DELETE FROM user_roles WHERE user_id='{TestDatabase.Employee}'; INSERT INTO user_roles(user_id,role_id) SELECT '{TestDatabase.Employee}',id FROM roles WHERE code='watcher';");
        using var watcher=factory.CreateApiClient(TestDatabase.Employee,"watcher");
        Assert.Equal(0,(await Page(watcher)).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden,(await watcher.PostAsJsonAsync(Url(),new{content="No permission"})).StatusCode);
    }

}

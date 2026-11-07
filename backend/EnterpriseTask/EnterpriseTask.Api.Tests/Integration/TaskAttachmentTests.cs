using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace EnterpriseTask.Api.Tests.Integration;

[Collection(PostgresCollection.Name)]
[Trait("Category","Integration")]
public sealed class TaskAttachmentTests(PostgresFixture postgres)
{
    private static string Url(Guid? task=null)=>$"/api/tasks/{task??TestDatabase.TaskId}/attachments";
    private static async Task Prepare(TestDatabase db)
    {
        await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync(TestDatabase.ReadMigration("0008_secure_task_attachments.sql"));
    }
    private static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());return json.RootElement.Clone();
    }
    private static async Task<HttpResponseMessage> Upload(HttpClient client,string name="tệp.txt",byte[]? bytes=null,string type="text/plain",Guid? task=null)
    {
        using var form=new MultipartFormDataContent();using var content=new ByteArrayContent(bytes??Encoding.UTF8.GetBytes("Nội dung có dấu"));
        content.Headers.ContentType=new MediaTypeHeaderValue(type);form.Add(content,"file",name);
        return await client.PostAsync(Url(task),form);
    }
    internal sealed class Storage : IAttachmentStorage
    {
        public string Bucket=>"task-attachments";
        public readonly Dictionary<string,byte[]> Objects=[];
        public bool FailPut,FailDelete,FailRead,WriteThenFail;
        public Func<Task>? AfterPut,BeforeRead;
        public async Task PutAsync(string key,byte[] bytes,string type,CancellationToken token)
        {
            if(WriteThenFail) { Objects[key]=bytes;throw new AttachmentStorageException(); }
            if(FailPut)throw new AttachmentStorageException();Objects[key]=bytes;if(AfterPut is not null)await AfterPut();
        }
        public Task DeleteAsync(string key,CancellationToken token)
        { if(FailDelete)throw new AttachmentStorageException();Objects.Remove(key);return Task.CompletedTask; }
        public async Task<byte[]> ReadAsync(string key,long max,CancellationToken token)
        { if(FailRead)throw new AttachmentStorageException();if(BeforeRead is not null)await BeforeRead();return Objects[key]; }
    }
    [PostgresFact]
    public async Task UploadDownloadPagingAndDeleteUseCanonicalMetadataAndExactlyOneEvent()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();
        await using var factory=new ApiFactory(db,storage);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var response=await Upload(admin,"../../Tài liệu.txt");Assert.Equal(HttpStatusCode.Created,response.StatusCode);
        var row=await Body(response);var id=row.GetProperty("id").GetGuid();Assert.Equal("Tài liệu.txt",row.GetProperty("fileName").GetString());
        Assert.False(row.TryGetProperty("objectKey",out _));Assert.False(row.TryGetProperty("fileUrl",out _));
        var key=Assert.Single(storage.Objects).Key;Assert.Matches($"^tasks/{TestDatabase.TaskId:N}/{id:N}/[0-9a-f]{{32}}$",key);
        Assert.DoesNotContain("Tài",key);Assert.DoesNotContain("..",key);
        var download=await admin.GetAsync(Url()+$"/{id}/download");Assert.Equal(HttpStatusCode.OK,download.StatusCode);
        Assert.Equal("Nội dung có dấu",await download.Content.ReadAsStringAsync());Assert.Equal("nosniff",download.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("no-store",download.Headers.CacheControl!.ToString());Assert.Equal("attachment",download.Content.Headers.ContentDisposition!.DispositionType);
        await Upload(admin,"b.txt");var page=await Body(await admin.GetAsync(Url()+"?pageSize=1&page=1"));
        Assert.Equal(2,page.GetProperty("total").GetInt32());Assert.Single(page.GetProperty("items").EnumerateArray());Assert.True(page.GetProperty("canUpload").GetBoolean());
        var other=await Body(await admin.GetAsync(Url()+"?pageSize=1&page=2"));Assert.NotEqual(page.GetProperty("items")[0].GetProperty("id").GetGuid(),other.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NoContent,(await admin.DeleteAsync(Url()+$"/{id}")).StatusCode);
        Assert.False(storage.Objects.ContainsKey(key));Assert.Equal(HttpStatusCode.NotFound,(await admin.GetAsync(Url()+$"/{id}/download")).StatusCode);
        Assert.Equal(1L,await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action='task.attachment_deleted';"));
        Assert.Equal(2L,await db.ScalarAsync<long>("SELECT count(*) FROM task_activities WHERE action_type='attachment_added';"));
        Assert.Equal(1L,await db.ScalarAsync<long>("SELECT count(*) FROM task_activities WHERE action_type='attachment_deleted';"));
        Assert.DoesNotContain("Tài liệu",await db.ScalarAsync<string>("SELECT coalesce(string_agg(new_value::text,''),'') FROM audit_logs WHERE entity_name='attachment';"));
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.GetAsync(Url()+"?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.GetAsync(Url()+"?page=0")).StatusCode);
    }
    [PostgresFact]
    public async Task AuthorizationConcealsIdorConfidentialAndArchivedFiles_AndEnforcesDedicatedPermissions()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();await using var factory=new ApiFactory(db,storage);
        using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");var id=(await Body(await Upload(admin))).GetProperty("id").GetGuid();
        using var outsider=factory.CreateApiClient(TestDatabase.Employee);using var manager=factory.CreateApiClient(TestDatabase.Manager,"manager");
        foreach(var client in new[]{outsider,manager})
        {
            Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(Url())).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(Url()+$"/{id}/download")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,(await client.DeleteAsync(Url()+$"/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,(await Upload(client)).StatusCode);
        }
        using var owner=factory.CreateApiClient(TestDatabase.Owner);Assert.Equal(HttpStatusCode.OK,(await owner.GetAsync(Url()+$"/{id}/download")).StatusCode);
        await db.ExecuteAsync("DELETE FROM role_permissions WHERE permission_id IN(SELECT id FROM permissions WHERE code IN ('file.upload','file.delete')) AND role_id=(SELECT id FROM roles WHERE code='employee');");
        Assert.Equal(HttpStatusCode.Forbidden,(await Upload(owner)).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await owner.DeleteAsync(Url()+$"/{id}")).StatusCode);
        Assert.False((await Body(await owner.GetAsync(Url()))).GetProperty("canUpload").GetBoolean());
        using var anonymous=factory.CreateApiClient();Assert.Equal(HttpStatusCode.Unauthorized,(await anonymous.GetAsync(Url())).StatusCode);
        await db.ExecuteAsync("UPDATE tasks SET is_confidential=false; INSERT INTO departments(company_id,code,name) VALUES(1,'OTHER','Other'); UPDATE tasks SET department_id=2;");
        Assert.Equal(HttpStatusCode.NotFound,(await manager.GetAsync(Url())).StatusCode);
        await db.ExecuteAsync("UPDATE tasks SET archived_at=now();");Assert.Equal(HttpStatusCode.NotFound,(await admin.GetAsync(Url()+$"/{id}/download")).StatusCode);
    }
    [PostgresFact]
    public async Task ContentSignatureExtensionTypeSizeAndMultipartBoundsRejectBeforeStorage()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();await using var factory=new ApiFactory(db,storage);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        foreach(var sample in new[]{("evil.exe","text/plain",Encoding.UTF8.GetBytes("text")),("fake.png","image/png",Encoding.UTF8.GetBytes("not a PNG")),
            ("file.txt","image/png",Encoding.UTF8.GetBytes("text")),("file.txt","text/plain",new byte[]{77,90,0,255}),
            ("file.pdf","application/pdf",Encoding.UTF8.GetBytes("%PDF-1.7 no EOF"))})
            Assert.Equal(HttpStatusCode.UnsupportedMediaType,(await Upload(admin,sample.Item1,sample.Item3,sample.Item2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await Upload(admin,bytes:[])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await Upload(admin,bytes:new byte[10485761])).StatusCode);
        using var form=new MultipartFormDataContent();form.Add(new StringContent("one"),"file","a.txt");form.Add(new StringContent("two"),"file","b.txt");
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PostAsync(Url(),form)).StatusCode);Assert.Empty(storage.Objects);
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM attachments;"));
        Assert.Equal(HttpStatusCode.Created,(await Upload(admin,"file.pdf",Encoding.UTF8.GetBytes("%PDF-1.7\n%%EOF"),"application/pdf")).StatusCode);
    }
    [PostgresFact]
    public async Task MetadataEventFailureAndAmbiguousStorageFailureCompensateWithoutOrphans()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();await using var factory=new ApiFactory(db,storage);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        await db.ExecuteAsync("CREATE FUNCTION reject_attachment_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NEW.action_type='attachment_added' THEN RAISE EXCEPTION 'injected'; END IF; RETURN NEW; END $$; CREATE TRIGGER reject_attachment_event BEFORE INSERT ON task_activities FOR EACH ROW EXECUTE FUNCTION reject_attachment_event();");
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await Upload(admin)).StatusCode);Assert.Empty(storage.Objects);
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM attachments;"));Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE entity_name='attachment';"));
        await db.ExecuteAsync("DROP TRIGGER reject_attachment_event ON task_activities;");storage.WriteThenFail=true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await Upload(admin)).StatusCode);Assert.Empty(storage.Objects);Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM attachments;"));
        storage.WriteThenFail=false;storage.FailPut=true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await Upload(admin)).StatusCode);Assert.Empty(storage.Objects);
    }
    [PostgresFact]
    public async Task DurableCleanupRecoversOutageAndCrash_AndDeletionRetryAuditsExactlyOnce()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();await using var factory=new ApiFactory(db,storage);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        storage.WriteThenFail=true;storage.FailDelete=true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await Upload(admin)).StatusCode);Assert.Single(storage.Objects);
        Assert.Equal(0,(await Body(await admin.GetAsync(Url()))).GetProperty("total").GetInt32());
        await db.ExecuteAsync("UPDATE attachments SET created_at=now()-interval '20 minutes';");storage.WriteThenFail=false;storage.FailDelete=false;
        using(var scope=factory.Services.CreateScope())Assert.Equal(1,await scope.ServiceProvider.GetRequiredService<ITaskAttachmentService>().CleanupAsync(default));
        Assert.Empty(storage.Objects);Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM attachments;"));
        var id=(await Body(await Upload(admin))).GetProperty("id").GetGuid();storage.FailDelete=true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await admin.DeleteAsync(Url()+$"/{id}")).StatusCode);
        Assert.Equal(0,(await Body(await admin.GetAsync(Url()))).GetProperty("total").GetInt32());storage.FailDelete=false;
        Assert.Equal(HttpStatusCode.NoContent,(await admin.DeleteAsync(Url()+$"/{id}")).StatusCode);Assert.Empty(storage.Objects);
        using(var scope=factory.Services.CreateScope())Assert.Equal(0,await scope.ServiceProvider.GetRequiredService<ITaskAttachmentService>().CleanupAsync(default));
        Assert.Equal(1L,await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE action='task.attachment_deleted';"));
    }
    [PostgresFact]
    public async Task RlsUsesTaskConfidentialityAndHidesKeys_AndDirectMutationCannotBypassStorage()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();await using var factory=new ApiFactory(db,storage);using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var id=(await Body(await Upload(admin))).GetProperty("id").GetGuid();
        Assert.Equal(1L,await db.ScalarAsync<long>($"BEGIN; SET LOCAL ROLE authenticated; SET LOCAL request.jwt.claim.sub='{TestDatabase.Owner}'; SELECT count(id) FROM attachments;"));
        Assert.Equal(0L,await db.ScalarAsync<long>($"BEGIN; SET LOCAL ROLE authenticated; SET LOCAL request.jwt.claim.sub='{TestDatabase.Manager}'; SELECT count(id) FROM attachments;"));
        foreach(var sql in new[]{"SELECT object_key FROM attachments", "SELECT file_url FROM attachments", "DELETE FROM attachments", "UPDATE attachments SET status='available'"})
        {
            var error=await Assert.ThrowsAsync<PostgresException>(()=>db.ExecuteAsync($"BEGIN; SET LOCAL ROLE authenticated; SET LOCAL request.jwt.claim.sub='{TestDatabase.Admin}'; {sql}; COMMIT;"));Assert.Equal("42501",error.SqlState);
        }
        storage.FailRead=true;Assert.Equal(HttpStatusCode.ServiceUnavailable,(await admin.GetAsync(Url()+$"/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await admin.GetAsync($"/api/tasks/{TestDatabase.TaskId}")).StatusCode);
    }
    [PostgresFact]
    public async Task UpgradePreservesLegacyRowsAndMigrationRollsBackAtomicallyThenIsRepeatable()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync($"INSERT INTO attachments(task_id,file_name,file_url,file_size) VALUES('{TestDatabase.TaskId}','Cũ.pdf','legacy-placeholder',123);");
        await db.ExecuteAsync("CREATE TABLE schema_migrations(version text PRIMARY KEY,name text NOT NULL,checksum text NOT NULL,applied_at timestamptz NOT NULL DEFAULT now()); INSERT INTO schema_migrations(version,name,checksum) SELECT v,'fixture','fixture' FROM unnest(ARRAY['0001','0002','0005','0006','0007']) v; CREATE FUNCTION public.emit_task_attachment_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$;");
        await using var context=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(db.ConnectionString).Options);
        var migrator=new PostgresDatabaseMigrator(context,DatabaseConnectionOptions.From(db.ConnectionString));
        await Assert.ThrowsAsync<PostgresException>(()=>migrator.ApplyAsync(default));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.columns WHERE table_name='attachments' AND column_name='object_key';"));
        await db.ExecuteAsync("DROP FUNCTION public.emit_task_attachment_event();");await migrator.ApplyAsync(default);await migrator.ApplyAsync(default);
        Assert.Empty((await migrator.GetStatusAsync(default)).PendingMigrations);
        Assert.Equal("legacy-placeholder",await db.ScalarAsync<string>("SELECT file_url FROM attachments;"));Assert.Equal("legacy",await db.ScalarAsync<string>("SELECT status FROM attachments;"));
        Assert.Equal(2L,await db.ScalarAsync<long>("SELECT count(*) FROM permissions WHERE code IN ('file.upload','file.delete');"));
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM audit_logs WHERE entity_name='attachment';"));
        await using var factory=new ApiFactory(db,new Storage());using var admin=factory.CreateApiClient(TestDatabase.Admin,"admin");
        var row=(await Body(await admin.GetAsync(Url()))).GetProperty("items")[0];Assert.False(row.GetProperty("canDownload").GetBoolean());
    }
    [PostgresFact]
    public async Task ReservedStorageBucketDeniesDirectClientsEvenWithBroadExistingPolicies()
    {
        await using var db=await postgres.CreateDatabaseAsync();await TaskLifecycleTests.PrepareAsync(db);
        await db.ExecuteAsync("CREATE SCHEMA storage; CREATE TABLE storage.objects(id uuid DEFAULT gen_random_uuid(),bucket_id text); ALTER TABLE storage.objects ENABLE ROW LEVEL SECURITY; GRANT USAGE ON SCHEMA storage TO authenticated; GRANT SELECT,INSERT,UPDATE,DELETE ON storage.objects TO authenticated; CREATE POLICY broad_existing ON storage.objects FOR ALL TO authenticated USING(true) WITH CHECK(true); INSERT INTO storage.objects(bucket_id) VALUES('task-attachments'),('other-bucket');");
        await db.ExecuteAsync(TestDatabase.ReadMigration("0008_secure_task_attachments.sql"));
        Assert.Equal(1L,await db.ScalarAsync<long>($"BEGIN; SET LOCAL ROLE authenticated; SET LOCAL request.jwt.claim.sub='{TestDatabase.Admin}'; SELECT count(*) FROM storage.objects;"));
        var error=await Assert.ThrowsAsync<PostgresException>(()=>db.ExecuteAsync("BEGIN; SET LOCAL ROLE authenticated; INSERT INTO storage.objects(bucket_id) VALUES('task-attachments'); COMMIT;"));Assert.Equal("42501",error.SqlState);
        await db.ExecuteAsync("BEGIN; SET LOCAL ROLE authenticated; INSERT INTO storage.objects(bucket_id) VALUES('other-bucket'); COMMIT;");
    }

    [PostgresFact]
    public async Task AccessRevokedDuringStorageIoIsRecheckedAndUploadIsCompensated()
    {
        await using var db=await postgres.CreateDatabaseAsync();await Prepare(db);var storage=new Storage();await using var factory=new ApiFactory(db,storage);
        using var owner=factory.CreateApiClient(TestDatabase.Owner);
        storage.AfterPut=()=>db.ExecuteAsync("UPDATE tasks SET archived_at=now();");
        Assert.Equal(HttpStatusCode.NotFound,(await Upload(owner)).StatusCode);Assert.Empty(storage.Objects);
        Assert.Equal(0L,await db.ScalarAsync<long>("SELECT count(*) FROM attachments;"));
        await db.ExecuteAsync("UPDATE tasks SET archived_at=NULL;");storage.AfterPut=null;
        var id=(await Body(await Upload(owner))).GetProperty("id").GetGuid();
        storage.BeforeRead=()=>db.ExecuteAsync("UPDATE tasks SET archived_at=now();");
        Assert.Equal(HttpStatusCode.NotFound,(await owner.GetAsync(Url()+$"/{id}/download")).StatusCode);
    }

}

using System.Data;
using System.Security.Cryptography;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskAttachmentCommands(ApplicationDbContext db, ITaskAccessReader access,
    IAttachmentStorage storage, AttachmentLimits limits, ILogger<PostgresTaskAttachmentCommands> logger)
    : PostgresCommandBase(db), ITaskAttachmentService
{
    private async Task Authorize(Guid actor, Guid task, string? permission, CancellationToken token)
    {
        if (!await access.CanAccessTaskAsync(actor,task,token)) throw new AttachmentRequestException(404,"Không tìm thấy công việc.");
        if (permission is not null && !await access.HasPermissionAsync(actor,permission,token)) throw new AttachmentRequestException(403,"Bạn không có quyền thực hiện thao tác với tệp.");
    }
    private Task Lock(CancellationToken token) => ExecuteAsync("SELECT pg_advisory_xact_lock(7312404);",[],token);
    public async Task<TaskAttachmentDto> UploadAsync(Guid actor, Guid task, string fileName, string contentType, Stream input, CancellationToken token)
    {
        await Authorize(actor,task,"file.upload",token);
        using var output=new MemoryStream();var buffer=new byte[81920];int n;
        while((n=await input.ReadAsync(buffer,token))>0)
        {
            if(output.Length+n>limits.MaxBytes) throw new AttachmentRequestException(400,"Tệp vượt quá dung lượng cho phép.");
            await output.WriteAsync(buffer.AsMemory(0,n),token);
        }
        var bytes=output.ToArray();if(bytes.Length==0)throw new AttachmentRequestException(400,"Tệp không được rỗng.");
        contentType=contentType.Trim().ToLowerInvariant();
        var name=AttachmentContentPolicy.Validate(fileName,contentType,bytes);
        var id=Guid.NewGuid();var key=$"tasks/{task:N}/{id:N}/{Guid.NewGuid():N}";
        var hash=Convert.ToHexStringLower(SHA256.HashData(bytes));
        // Commit a durable intent BEFORE touching external storage. Crash/outage compensation can find every key.
        await ExecuteInTransactionAsync(async()=>{
            await Lock(token);await Authorize(actor,task,"file.upload",token);
            await ExecuteAsync("""
                INSERT INTO attachments(id,task_id,file_name,file_url,file_size,content_type,uploaded_by,object_key,content_sha256,status,storage_bucket)
                VALUES(@id,@task,@name,'',@size,@type,@actor,@key,@hash,'pending',@bucket);
                """,[("@id",id),("@task",task),("@name",name),("@size",bytes.LongLength),("@type",contentType.ToLowerInvariant()),
                ("@actor",actor),("@key",key),("@hash",hash),("@bucket",storage.Bucket)],token);return true;
        },token);
        try
        {
            await storage.PutAsync(key,bytes,contentType.ToLowerInvariant(),token);
            return await ExecuteInTransactionAsync(async()=>{
                await Lock(token);await Authorize(actor,task,"file.upload",token);
                var changed=await ExecuteAsync("UPDATE attachments SET status='available' WHERE id=@id AND status='pending';",[("@id",id)],token);
                if(changed!=1)throw new AttachmentRequestException(409,"Tệp không còn ở trạng thái chờ tải lên.");
                return (await Find(task,id,token)).Dto;
            },token);
        }
        catch
        {
            // Cancellation must not cancel compensation. Durable pending state survives failed compensation.
            using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(70));
            try
            {
                // A lost commit acknowledgement must not delete bytes of a successfully committed row.
                var persisted=(await QueryAsync(Columns+" WHERE a.id=@id;",Map,[("@id",id)],cleanup.Token)).SingleOrDefault();
                if(persisted?.Dto.Status=="available")return persisted.Dto;
                if(persisted is null || persisted.Dto.Status=="pending")
                {
                    await storage.DeleteAsync(key,cleanup.Token);
                    await ExecuteAsync("DELETE FROM attachments WHERE id=@id AND status='pending';",[("@id",id)],cleanup.Token);
                }
            }
            catch { logger.LogWarning("Attachment compensation deferred for {AttachmentId}",id); }
            throw;
        }
    }
    public async Task DeleteAsync(Guid actor, Guid task, Guid id, CancellationToken token)
    {
        var row=await ExecuteInTransactionAsync(async()=>{
            await Lock(token);await Authorize(actor,task,"file.delete",token);
            var found=await Find(task,id,token,"'available','legacy','deleting'");
            if(found.Dto.Status=="legacy")throw new AttachmentRequestException(409,"Metadata cũ được giữ lại; chưa hỗ trợ xóa trong luồng này.");
            if(found.Bucket!=storage.Bucket)throw new AttachmentStorageException();
            await ExecuteAsync("UPDATE attachments SET status='deleting',cleanup_actor_id=coalesce(cleanup_actor_id,@actor) WHERE id=@id;",[("@id",id),("@actor",actor)],token);
            return found;
        },token);
        await storage.DeleteAsync(row.Key!,token);
        await FinishDelete(id,token);
    }
    private Task<int> FinishDelete(Guid id,CancellationToken token)=>ExecuteInTransactionAsync(()=>ExecuteAsync(
        "UPDATE attachments SET status='deleted',deleted_at=now() WHERE id=@id AND status='deleting';",[("@id",id)],token),token);
    public async Task<int> CleanupAsync(CancellationToken token)
    {
        // Independent scopes/concurrent workers safely claim rows using SKIP LOCKED.
        await using var tx=await DbContext.Database.BeginTransactionAsync(token);
        var rows=await QueryAsync("""
            SELECT id,object_key,status,storage_bucket FROM attachments WHERE status='deleting'
             OR (status='pending' AND created_at < now()-interval '15 minutes')
            ORDER BY created_at,id LIMIT 20 FOR UPDATE SKIP LOCKED;
            """,r=>(Id:r.GetGuidValue("id"),Key:r.GetStringValue("object_key"),Status:r.GetStringValue("status"),Bucket:r.GetStringValue("storage_bucket")),token);
        var done=0;
        foreach(var row in rows)
        {
            if(row.Bucket!=storage.Bucket)continue;
            try { await storage.DeleteAsync(row.Key,token); }
            catch(AttachmentStorageException){logger.LogWarning("Attachment cleanup deferred for {AttachmentId}",row.Id);continue;}
            if(row.Status=="pending")await ExecuteAsync("DELETE FROM attachments WHERE id=@id;",[("@id",row.Id)],token);
            else await FinishDelete(row.Id,token);
            done++;
        }
        await tx.CommitAsync(token);return done;
    }
}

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
    /// <param name="permission">Needed for a change; null only reads.</param>
    private async Task Authorize(Guid actor, AttachmentOwner owner, string? permission, CancellationToken token)
    {
        string? requestStatus=null;
        if(owner.IsRequest)
        {
            requestStatus=await ExecuteScalarAsync<string>("SELECT status::text FROM inter_department_requests WHERE id=@id AND public.can_access_inter_request_as(@actor,id);",[("@id",owner.Id),("@actor",actor)],token);
            if(requestStatus is null)throw new AttachmentRequestException(404,"Không tìm thấy phiếu yêu cầu.");
        }
        else if (!await access.CanAccessTaskAsync(actor,owner.Id,token)) throw new AttachmentRequestException(404,"Không tìm thấy công việc.");
        if (permission is null) return;
        if (!await access.HasPermissionAsync(actor,permission,token)) throw new AttachmentRequestException(403,"Bạn không có quyền thực hiện thao tác với tệp.");
        if (requestStatus is not null && Ended(requestStatus)) throw new AttachmentRequestException(409,"Phiếu đã kết thúc nên không đổi được tệp.");
    }
    private static bool Ended(string requestStatus) => requestStatus is "closed" or "rejected" or "cancelled";
    private Task<bool> IsAdminAsync(Guid actor,CancellationToken token)=>ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM user_roles ur JOIN roles r ON r.id=ur.role_id WHERE ur.user_id=@actor AND r.code='admin');",[("@actor",actor)],token);
    // Keeps the owner as it is until the change is saved: tasks by their usual lock, a request by its row.
    private Task Lock(AttachmentOwner owner,CancellationToken token) => owner.IsRequest
        ? ExecuteAsync("SELECT 1 FROM inter_department_requests WHERE id=@id FOR SHARE;",[("@id",owner.Id)],token)
        : ExecuteAsync("SELECT pg_advisory_xact_lock(7312404);",[],token);
    public Task CheckUploadAsync(Guid actor, AttachmentOwner owner, CancellationToken token) => Authorize(actor,owner,"file.upload",token);
    public async Task<TaskAttachmentDto> UploadAsync(Guid actor, AttachmentOwner owner, string fileName, string contentType, Stream input, CancellationToken token)
    {
        await Authorize(actor,owner,"file.upload",token);
        using var output=new MemoryStream();var buffer=new byte[81920];int n;
        while((n=await input.ReadAsync(buffer,token))>0)
        {
            if(output.Length+n>limits.MaxBytes) throw new AttachmentRequestException(400,"Tệp vượt quá dung lượng cho phép.");
            await output.WriteAsync(buffer.AsMemory(0,n),token);
        }
        var bytes=output.ToArray();if(bytes.Length==0)throw new AttachmentRequestException(400,"Tệp không được rỗng.");
        contentType=contentType.Trim().ToLowerInvariant();
        var name=AttachmentContentPolicy.Validate(fileName,contentType,bytes);
        var id=Guid.NewGuid();var key=$"{(owner.IsRequest?"requests":"tasks")}/{owner.Id:N}/{id:N}/{Guid.NewGuid():N}";
        var hash=Convert.ToHexStringLower(SHA256.HashData(bytes));
        // Commit a durable intent BEFORE touching external storage. Crash/outage compensation can find every key.
        await ExecuteInTransactionAsync(async()=>{
            await Lock(owner,token);await Authorize(actor,owner,"file.upload",token);
            await ExecuteAsync("""
                INSERT INTO attachments(id,task_id,inter_request_id,file_name,file_url,file_size,content_type,uploaded_by,object_key,content_sha256,status,storage_bucket)
                VALUES(@id,@task,@request,@name,'',@size,@type,@actor,@key,@hash,'pending',@bucket);
                """,[("@id",id),("@task",owner.IsRequest?null:owner.Id),("@request",owner.IsRequest?owner.Id:null),("@name",name),("@size",bytes.LongLength),("@type",contentType.ToLowerInvariant()),
                ("@actor",actor),("@key",key),("@hash",hash),("@bucket",storage.Bucket)],token);return true;
        },token);
        try
        {
            await storage.PutAsync(key,bytes,contentType.ToLowerInvariant(),token);
            return await ExecuteInTransactionAsync(async()=>{
                await Lock(owner,token);await Authorize(actor,owner,"file.upload",token);
                var changed=await ExecuteAsync("UPDATE attachments SET status='available' WHERE id=@id AND status='pending';",[("@id",id)],token);
                if(changed!=1)throw new AttachmentRequestException(409,"Tệp không còn ở trạng thái chờ tải lên.");
                return (await Find(owner,id,token)).Dto;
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
    public async Task DeleteAsync(Guid actor, AttachmentOwner owner, Guid id, CancellationToken token)
    {
        var row=await ExecuteInTransactionAsync(async()=>{
            await Lock(owner,token);await Authorize(actor,owner,"file.delete",token);
            var found=await Find(owner,id,token,"'available','legacy','deleting'");
            if(found.Dto.Status=="legacy")throw new AttachmentRequestException(409,"Metadata cũ được giữ lại; chưa hỗ trợ xóa trong luồng này.");
            // Two departments share a request, so neither removes what the other one sent.
            if(owner.IsRequest && found.Dto.UploadedBy!=actor && !await IsAdminAsync(actor,token))throw new AttachmentRequestException(403,"Chỉ người tải lên mới xóa được tệp này.");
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

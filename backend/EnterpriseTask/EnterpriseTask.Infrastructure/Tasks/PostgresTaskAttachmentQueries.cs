using System.Data;
using System.Security.Cryptography;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskAttachmentCommands
{
    private const string Columns = """
        SELECT a.id,a.task_id,a.inter_request_id,a.file_name,a.file_size,a.content_type,a.uploaded_by,a.created_at,a.status,p.full_name,
          a.object_key,a.content_sha256,a.storage_bucket FROM attachments a LEFT JOIN profiles p ON p.id=a.uploaded_by
        """;
    private sealed record Stored(TaskAttachmentDto Dto, string? Key, string? Hash, string? Bucket);
    private static Stored Map(System.Data.Common.DbDataReader r) => new(new(r.GetGuidValue("id"),r.GetNullableGuid("task_id"),r.GetNullableGuid("inter_request_id"),
        r.GetStringValue("file_name"),r.GetNullableInt64("file_size") ?? 0,r.GetNullableString("content_type") ?? "application/octet-stream",
        r.GetNullableGuid("uploaded_by"),r.GetNullableString("full_name"),r.GetDateTimeOffsetValue("created_at"),
        r.GetStringValue("status"),r.GetStringValue("status")=="available",false),r.GetNullableString("object_key"),r.GetNullableString("content_sha256"),r.GetNullableString("storage_bucket"));
    private static string Column(AttachmentOwner owner) => owner.IsRequest ? "inter_request_id" : "task_id";
    private async Task<Stored> Find(AttachmentOwner owner, Guid id, CancellationToken token, string states="'available','legacy'")
        => (await QueryAsync(Columns+$" WHERE a.{Column(owner)}=@owner AND a.id=@id AND a.status IN ({states}) AND a.deleted_at IS NULL;",Map,
            [("@owner",owner.Id),("@id",id)],token)).SingleOrDefault() ?? throw new AttachmentRequestException(404,"Không tìm thấy tệp.");
    public async Task<TaskAttachmentPageDto> ListAsync(Guid actor, AttachmentOwner owner, TaskAttachmentPageQuery query, CancellationToken token)
    {
        await using var tx=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,token);
        await Authorize(actor,owner,null,token);
        var where=$"a.{Column(owner)}=@owner AND a.status IN ('available','legacy') AND a.deleted_at IS NULL AND public.{(owner.IsRequest?"can_access_inter_request_as":"can_access_task_as")}(@actor,a.{Column(owner)})";
        var args=new (string Name, object? Value)[]{("@owner",owner.Id),("@actor",actor),("@take",query.PageSize),("@skip",((long)query.Page-1)*query.PageSize)};
        var count=await ExecuteScalarAsync<long>($"SELECT count(*) FROM attachments a WHERE {where};",args,token);
        var rows=await QueryAsync(Columns+$" WHERE {where} ORDER BY a.created_at DESC,a.id DESC LIMIT @take OFFSET @skip;",Map,args,token);
        var upload=await access.HasPermissionAsync(actor,"file.upload",token);var delete=await access.HasPermissionAsync(actor,"file.delete",token);
        var anyFile=true;
        if(owner.IsRequest)
        {
            if(Ended(await ExecuteScalarAsync<string>("SELECT status::text FROM inter_department_requests WHERE id=@id;",[("@id",owner.Id)],token) ?? ""))upload=delete=false;
            anyFile=await IsAdminAsync(actor,token);
        }
        await tx.CommitAsync(token);
        return new(rows.Select(x=>x.Dto with { CanDelete=delete && x.Dto.CanDownload && (anyFile || x.Dto.UploadedBy==actor) }).ToArray(),count,query.Page,query.PageSize,upload,delete,limits.MaxBytes,AttachmentContentPolicy.Extensions);
    }
    public async Task<AttachmentDownload> DownloadAsync(Guid actor, AttachmentOwner owner, Guid id, CancellationToken token)
    {
        await Authorize(actor,owner,null,token);var row=await Find(owner,id,token);
        if(!row.Dto.CanDownload)throw new AttachmentRequestException(409,"Tệp cũ chưa có nội dung lưu trữ.");
        if(row.Bucket!=storage.Bucket)throw new AttachmentStorageException();
        var bytes=await storage.ReadAsync(row.Key!,limits.MaxBytes,token);
        if(bytes.LongLength!=row.Dto.FileSize || Convert.ToHexStringLower(SHA256.HashData(bytes))!=row.Hash)throw new AttachmentStorageException();
        // Re-check after external I/O so revoked access is not served from a stale check.
        await Authorize(actor,owner,null,token);
        return new(bytes,row.Dto.FileName,row.Dto.ContentType);
    }
}

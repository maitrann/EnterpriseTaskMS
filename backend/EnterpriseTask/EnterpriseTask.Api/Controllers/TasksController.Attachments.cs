using System.Data.Common;
using EnterpriseTask.Application.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace EnterpriseTask.Api.Controllers;

public sealed partial class TasksController
{
    [HttpGet("{id:guid}/attachments")]
    public Task<ActionResult> GetAttachments(Guid id, [FromQuery] TaskAttachmentPageQuery query,
        [FromServices] ITaskAttachmentService attachments, CancellationToken token)
        => AttachmentAction(async actor => Ok(await attachments.ListAsync(actor,id,query,token)));

    [HttpPost("{id:guid}/attachments")]
    [Consumes("multipart/form-data")]
    [StreamingMultipart]
    [EnableRateLimiting("AttachmentUpload")]
    [RequestSizeLimit(10 * 1024 * 1024 + 65536)]
    public Task<ActionResult> UploadAttachment(Guid id, [FromServices] ITaskAttachmentService attachments,
        [FromServices] ITaskAccessReader access, [FromServices] AttachmentLimits limits, CancellationToken token)
        => AttachmentAction(async actor =>
        {
            // Authorization before reading the body; stream multipart into bounded memory, never temp files.
            if (!await access.CanAccessTaskAsync(actor,id,token)) return NotFound();
            if (!await access.HasPermissionAsync(actor,"file.upload",token)) return Forbid();
            if (!MediaTypeHeaderValue.TryParse(Request.ContentType,out var media) || !media.MediaType.Equals("multipart/form-data",StringComparison.OrdinalIgnoreCase))
                throw new AttachmentRequestException(415,"Yêu cầu phải là multipart/form-data.");
            var boundary=HeaderUtilities.RemoveQuotes(media.Boundary).Value;
            if (string.IsNullOrEmpty(boundary) || boundary.Length>128) throw new AttachmentRequestException(400,"Multipart boundary không hợp lệ.");
            var reader=new MultipartReader(boundary,Request.Body) { BodyLengthLimit=limits.MaxBytes+1, HeadersCountLimit=8, HeadersLengthLimit=8192 };
            var section=await reader.ReadNextSectionAsync(token);
            if(section is null || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition,out var disposition)
                || HeaderUtilities.RemoveQuotes(disposition.Name).Value!="file" || !disposition.IsFileDisposition())
                throw new AttachmentRequestException(400,"Cần gửi đúng một tệp trong trường file.");
            var name=HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value ?? "";
            using var data=new MemoryStream();var buffer=new byte[81920];int n;
            while((n=await section.Body.ReadAsync(buffer,token))>0)
            {
                if(data.Length+n>limits.MaxBytes)throw new AttachmentRequestException(400,"Tệp vượt quá dung lượng cho phép.");
                await data.WriteAsync(buffer.AsMemory(0,n),token);
            }
            if(await reader.ReadNextSectionAsync(token) is not null)throw new AttachmentRequestException(400,"Mỗi yêu cầu chỉ được gửi một tệp.");
            data.Position=0;
            var result=await attachments.UploadAsync(actor,id,name,section.ContentType ?? "",data,token);
            return CreatedAtAction(nameof(GetAttachments),new {id},result);
        });

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/download")]
    public Task<ActionResult> DownloadAttachment(Guid id, Guid attachmentId, [FromServices] ITaskAttachmentService attachments, CancellationToken token)
        => AttachmentAction(async actor =>
        {
            var result=await attachments.DownloadAsync(actor,id,attachmentId,token);
            Response.Headers.CacheControl="private, no-store";
            Response.Headers["X-Content-Type-Options"]="nosniff";
            return File(result.Bytes,result.ContentType,result.FileName);
        });

    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
    [EnableRateLimiting("ApiMutation")]
    public Task<ActionResult> DeleteAttachment(Guid id, Guid attachmentId, [FromServices] ITaskAttachmentService attachments, CancellationToken token)
        => AttachmentAction(async actor => { await attachments.DeleteAsync(actor,id,attachmentId,token);return NoContent(); });

    private async Task<ActionResult> AttachmentAction(Func<Guid,Task<ActionResult>> action)
    {
        if(!TryGetActorId(out var actor))return Unauthorized();
        try { return await action(actor); }
        catch(AttachmentRequestException e) { return Problem(statusCode:e.StatusCode,title:e.Message); }
        catch(IOException) { return Problem(statusCode:400,title:"Dữ liệu tệp không hợp lệ hoặc vượt quá giới hạn."); }
        catch(Exception e) when(e is AttachmentStorageException or DbException)
        { return Problem(statusCode:503,title:"Chưa hoàn tất thao tác với tệp. Vui lòng tải lại danh sách và thử lại."); }
    }
}

// Prevent MVC value providers from reading/buffering the multipart body before the action.
[AttributeUsage(AttributeTargets.Method)]
internal sealed class StreamingMultipartAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        for(var i=context.ValueProviderFactories.Count-1;i>=0;i--)
            if(context.ValueProviderFactories[i] is FormValueProviderFactory or FormFileValueProviderFactory or JQueryFormValueProviderFactory)
                context.ValueProviderFactories.RemoveAt(i);
    }
    public void OnResourceExecuted(ResourceExecutedContext context) { }
}

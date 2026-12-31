using System.Data.Common;
using EnterpriseTask.Api.Auth;
using EnterpriseTask.Application.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace EnterpriseTask.Api.Controllers;

/// <summary>The file requests shared by tasks and inter-department requests.</summary>
internal static class AttachmentEndpoints
{
    // The largest file plus the multipart framing around it.
    public const int RequestLimit = 10 * 1024 * 1024 + 65536;

    public static Task<ActionResult> ListAttachmentsAsync(this ControllerBase controller, AttachmentOwner owner, TaskAttachmentPageQuery query, ITaskAttachmentService attachments, CancellationToken token)
        => controller.RunAsync(async actor => controller.Ok(await attachments.ListAsync(actor,owner,query,token)));

    public static Task<ActionResult> UploadAttachmentAsync(this ControllerBase controller, AttachmentOwner owner, string listAction, ITaskAttachmentService attachments, AttachmentLimits limits, CancellationToken token)
        => controller.RunAsync(async actor =>
        {
            // Authorization before reading the body; stream multipart into bounded memory, never temp files.
            await attachments.CheckUploadAsync(actor,owner,token);
            if (!MediaTypeHeaderValue.TryParse(controller.Request.ContentType,out var media) || !media.MediaType.Equals("multipart/form-data",StringComparison.OrdinalIgnoreCase))
                throw new AttachmentRequestException(415,"Yêu cầu phải là multipart/form-data.");
            var boundary=HeaderUtilities.RemoveQuotes(media.Boundary).Value;
            if (string.IsNullOrEmpty(boundary) || boundary.Length>128) throw new AttachmentRequestException(400,"Multipart boundary không hợp lệ.");
            var reader=new MultipartReader(boundary,controller.Request.Body) { BodyLengthLimit=limits.MaxBytes+1, HeadersCountLimit=8, HeadersLengthLimit=8192 };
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
            var result=await attachments.UploadAsync(actor,owner,name,section.ContentType ?? "",data,token);
            return controller.CreatedAtAction(listAction,new {id=owner.Id},result);
        });

    public static Task<ActionResult> DownloadAttachmentAsync(this ControllerBase controller, AttachmentOwner owner, Guid attachmentId, ITaskAttachmentService attachments, CancellationToken token)
        => controller.RunAsync(async actor =>
        {
            var result=await attachments.DownloadAsync(actor,owner,attachmentId,token);
            controller.Response.Headers.CacheControl="private, no-store";
            controller.Response.Headers["X-Content-Type-Options"]="nosniff";
            return controller.File(result.Bytes,result.ContentType,result.FileName);
        });

    public static Task<ActionResult> DeleteAttachmentAsync(this ControllerBase controller, AttachmentOwner owner, Guid attachmentId, ITaskAttachmentService attachments, CancellationToken token)
        => controller.RunAsync(async actor => { await attachments.DeleteAsync(actor,owner,attachmentId,token);return controller.NoContent(); });

    private static async Task<ActionResult> RunAsync(this ControllerBase controller, Func<Guid,Task<ActionResult>> action)
    {
        if(!ClaimsPrincipalScopeReader.TryGetUserId(controller.User,out var actor))return controller.Unauthorized();
        try { return await action(actor); }
        catch(AttachmentRequestException e) { return controller.Problem(statusCode:e.StatusCode,title:e.Message); }
        catch(IOException) { return controller.Problem(statusCode:400,title:"Dữ liệu tệp không hợp lệ hoặc vượt quá giới hạn."); }
        catch(Exception e) when(e is AttachmentStorageException or DbException)
        { return controller.Problem(statusCode:503,title:"Chưa hoàn tất thao tác với tệp. Vui lòng tải lại danh sách và thử lại."); }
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

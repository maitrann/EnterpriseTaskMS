using EnterpriseTask.Application.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

public sealed partial class TasksController
{
    [HttpGet("{id:guid}/attachments")]
    public Task<ActionResult> GetAttachments(Guid id, [FromQuery] TaskAttachmentPageQuery query, [FromServices] ITaskAttachmentService attachments, CancellationToken token)
        => this.ListAttachmentsAsync(AttachmentOwner.OfTask(id), query, attachments, token);

    [HttpPost("{id:guid}/attachments")]
    [Consumes("multipart/form-data")]
    [StreamingMultipart]
    [EnableRateLimiting("AttachmentUpload")]
    [RequestSizeLimit(AttachmentEndpoints.RequestLimit)]
    public Task<ActionResult> UploadAttachment(Guid id, [FromServices] ITaskAttachmentService attachments, [FromServices] AttachmentLimits limits, CancellationToken token)
        => this.UploadAttachmentAsync(AttachmentOwner.OfTask(id), nameof(GetAttachments), attachments, limits, token);

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/download")]
    public Task<ActionResult> DownloadAttachment(Guid id, Guid attachmentId, [FromServices] ITaskAttachmentService attachments, CancellationToken token)
        => this.DownloadAttachmentAsync(AttachmentOwner.OfTask(id), attachmentId, attachments, token);

    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
    [EnableRateLimiting("ApiMutation")]
    public Task<ActionResult> DeleteAttachment(Guid id, Guid attachmentId, [FromServices] ITaskAttachmentService attachments, CancellationToken token)
        => this.DeleteAttachmentAsync(AttachmentOwner.OfTask(id), attachmentId, attachments, token);
}

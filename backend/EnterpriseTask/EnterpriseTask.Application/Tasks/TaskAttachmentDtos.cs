using System.ComponentModel.DataAnnotations;
namespace EnterpriseTask.Application.Tasks;

public sealed class TaskAttachmentPageQuery
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 25;
}
/// <summary>What a file belongs to: a task or an inter-department request.</summary>
public readonly record struct AttachmentOwner(Guid Id, bool IsRequest)
{
    public static AttachmentOwner OfTask(Guid id) => new(id, false);
    public static AttachmentOwner OfRequest(Guid id) => new(id, true);
}
public sealed record TaskAttachmentDto(Guid Id, Guid? TaskId, Guid? RequestId, string FileName, long FileSize, string ContentType,
    Guid? UploadedBy, string? UploaderName, DateTimeOffset CreatedAt, string Status, bool CanDownload, bool CanDelete);
public sealed record TaskAttachmentPageDto(IReadOnlyList<TaskAttachmentDto> Items, long Total, int Page, int PageSize,
    bool CanUpload, bool CanDelete, long MaxBytes, IReadOnlyList<string> AllowedExtensions);
public sealed record AttachmentDownload(byte[] Bytes, string FileName, string ContentType);
public sealed class AttachmentRequestException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
public interface ITaskAttachmentService
{
    Task<TaskAttachmentPageDto> ListAsync(Guid actor, AttachmentOwner owner, TaskAttachmentPageQuery query, CancellationToken token);
    /// <summary>Throws unless this person may add a file here. Call it before reading the upload.</summary>
    Task CheckUploadAsync(Guid actor, AttachmentOwner owner, CancellationToken token);
    Task<TaskAttachmentDto> UploadAsync(Guid actor, AttachmentOwner owner, string fileName, string contentType, Stream input, CancellationToken token);
    Task<AttachmentDownload> DownloadAsync(Guid actor, AttachmentOwner owner, Guid id, CancellationToken token);
    Task DeleteAsync(Guid actor, AttachmentOwner owner, Guid id, CancellationToken token);
    Task<int> CleanupAsync(CancellationToken token);
}

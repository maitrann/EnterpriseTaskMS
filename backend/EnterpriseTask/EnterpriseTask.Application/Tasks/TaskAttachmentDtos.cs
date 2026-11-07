using System.ComponentModel.DataAnnotations;
namespace EnterpriseTask.Application.Tasks;

public sealed class TaskAttachmentPageQuery
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 25;
}
public sealed record TaskAttachmentDto(Guid Id, Guid TaskId, string FileName, long FileSize, string ContentType,
    Guid? UploadedBy, string? UploaderName, DateTimeOffset CreatedAt, string Status, bool CanDownload);
public sealed record TaskAttachmentPageDto(IReadOnlyList<TaskAttachmentDto> Items, long Total, int Page, int PageSize,
    bool CanUpload, bool CanDelete, long MaxBytes, IReadOnlyList<string> AllowedExtensions);
public sealed record AttachmentDownload(byte[] Bytes, string FileName, string ContentType);
public sealed class AttachmentRequestException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
public interface ITaskAttachmentService
{
    Task<TaskAttachmentPageDto> ListAsync(Guid actor, Guid task, TaskAttachmentPageQuery query, CancellationToken token);
    Task<TaskAttachmentDto> UploadAsync(Guid actor, Guid task, string fileName, string contentType, Stream input, CancellationToken token);
    Task<AttachmentDownload> DownloadAsync(Guid actor, Guid task, Guid id, CancellationToken token);
    Task DeleteAsync(Guid actor, Guid task, Guid id, CancellationToken token);
    Task<int> CleanupAsync(CancellationToken token);
}

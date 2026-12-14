using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Notifications;

/// <summary>
/// One notification of the current user (P2-04). Text is generic; <see cref="TaskId"/> and
/// <see cref="TaskCode"/> are filled only when the reader can still open that task.
/// </summary>
public sealed record NotificationDto(
    Guid Id,
    string Type,
    string Title,
    string? ReferenceType,
    string? ReferenceId,
    Guid? TaskId,
    string? TaskCode,
    Guid? RequestId,
    Guid? ActorId,
    string? ActorName,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public sealed record UnreadCountDto(int Count);

public sealed record MarkAllReadResultDto(int Updated);

public sealed class NotificationQuery
{
    public const int MaxPageSize = 50;

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public bool UnreadOnly { get; set; }

    public string? Validate()
    {
        if (Page < 1) return "page must be 1 or greater.";
        if (PageSize < 1 || PageSize > MaxPageSize) return $"pageSize must be between 1 and {MaxPageSize}.";
        return null;
    }
}

public interface INotificationService
{
    Task<PagedResult<NotificationDto>> GetAsync(Guid userId, NotificationQuery query, CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken);
    /// <summary>Marks one own notification read. False when it does not exist or is not the caller's.</summary>
    Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken);
    Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken);
}

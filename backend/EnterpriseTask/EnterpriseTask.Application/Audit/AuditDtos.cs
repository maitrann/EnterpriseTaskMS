using System.Text.Json;
using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Audit;

/// <summary>One row of the system audit log, for admins and department-scoped managers only.</summary>
public sealed record AuditLogDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    Guid? ActorId,
    string? ActorName,
    string Action,
    string EntityName,
    string EntityId,
    Guid? TaskId,
    long? DepartmentId,
    long? RelatedDepartmentId,
    Guid? CorrelationId,
    JsonElement? OldValue,
    JsonElement? NewValue,
    string? IpAddress,
    string? UserAgent);

/// <summary>One task timeline entry. Never carries IP address or user agent.</summary>
public sealed record TaskTimelineEntryDto(
    Guid Id,
    DateTimeOffset CreatedAt,
    Guid? ActorId,
    string? ActorName,
    string Action,
    string EntityName,
    string EntityId,
    Guid? CorrelationId,
    JsonElement? OldValue,
    JsonElement? NewValue);

public sealed record AuditLogQuery
{
    public const int MaxPageSize = 100;
    public const int MaxRangeDays = 92;

    public Guid? ActorId { get; init; }
    public string? EntityName { get; init; }
    public string? EntityId { get; init; }
    public string? Action { get; init; }
    public Guid? TaskId { get; init; }
    public long? DepartmentId { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;

    /// <summary>Returns a validation error message, or null when the query is acceptable.</summary>
    public string? Validate()
    {
        if (Page < 1) return "page must be 1 or greater.";
        if (PageSize < 1 || PageSize > MaxPageSize) return $"pageSize must be between 1 and {MaxPageSize}.";
        if (From is not null && To is not null && From > To) return "from must not be after to.";
        var (from, to) = Range();
        if (to - from > TimeSpan.FromDays(MaxRangeDays)) return $"The time range must not exceed {MaxRangeDays} days.";
        if (EntityName is { Length: > 120 } || EntityId is { Length: > 200 } || Action is { Length: > 120 }) return "Filter value is too long.";
        return null;
    }

    /// <summary>Effective range: defaults to the last 30 days ending now.</summary>
    public (DateTimeOffset From, DateTimeOffset To) Range()
    {
        var to = To ?? DateTimeOffset.UtcNow;
        var from = From ?? to.AddDays(-30);
        // PostgreSQL takes instants in UTC only; callers send the day of their own time zone.
        return (from.ToUniversalTime(), to.ToUniversalTime());
    }
}

public sealed record TimelineQuery
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;

    public string? Validate()
        => Page < 1 ? "page must be 1 or greater."
         : PageSize < 1 || PageSize > AuditLogQuery.MaxPageSize ? $"pageSize must be between 1 and {AuditLogQuery.MaxPageSize}."
         : null;
}

public interface IAuditQueries
{
    /// <summary>Rows visible to <paramref name="actorUserId"/>: admin all, manager own departments, others none.</summary>
    Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(Guid actorUserId, AuditLogQuery query, CancellationToken cancellationToken);

    /// <summary>Timeline of one task. The caller must have checked task access first.</summary>
    Task<PagedResult<TaskTimelineEntryDto>> GetTaskTimelineAsync(Guid actorUserId, Guid taskId, TimelineQuery query, CancellationToken cancellationToken);
}

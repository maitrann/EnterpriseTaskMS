using System.ComponentModel.DataAnnotations;
using EnterpriseTask.Domain.Tasks;

namespace EnterpriseTask.Application.Tasks;

public sealed record SavedTaskViewDto(Guid Id, string Name, IReadOnlyDictionary<string, string> Filters);

public sealed class SaveTaskViewRequest : IValidatableObject
{
    /// <summary>What a saved view may remember. Paging and the open task are left out on purpose.</summary>
    private static readonly HashSet<string> AllowedFilters =
        ["view", "search", "priorityId", "departmentId", "projectId", "assigneeId", "tag", "due", "dueFrom", "dueTo", "sort", "direction"];

    [Required, StringLength(60)] public string? Name { get; set; }
    [Required] public Dictionary<string, string>? Filters { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return new("A name is required.", [nameof(Name)]);
        if (Filters is null) yield break;
        if (Filters.Count == 0) yield return new("Choose at least one filter.", [nameof(Filters)]);
        if (Filters.Any(item => !AllowedFilters.Contains(item.Key) || string.IsNullOrWhiteSpace(item.Value) || item.Value.Length > 200))
            yield return new("Unsupported filter.", [nameof(Filters)]);
    }
}

/// <param name="Current">Tasks in the column now, counted over what the reader may open.</param>
public sealed record TaskColumnLimitDto(long StatusId, int MaxTasks, int Current);
public sealed record TaskColumnLimitsDto(bool CanEdit, IReadOnlyList<TaskColumnLimitDto> Limits);

public sealed class SetTaskColumnLimitRequest : IValidatableObject
{
    [Required, Range(1, long.MaxValue)] public long? DepartmentId { get; set; }
    [Required] public long? StatusId { get; set; }
    /// <summary>Null removes the limit.</summary>
    [Range(1, 500)] public int? MaxTasks { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (StatusId is { } status && status is not (TaskStatusIds.Assigned or TaskStatusIds.InProgress or TaskStatusIds.PendingReview))
            yield return new("This column cannot have a limit.", [nameof(StatusId)]);
    }
}

public interface ITaskBoardSettings
{
    public const int MaxViews = 20;

    Task<IReadOnlyList<SavedTaskViewDto>> GetViewsAsync(Guid actorUserId, CancellationToken cancellationToken);
    /// <summary>Saving under a name that exists replaces that view. Null when the person already has the maximum number.</summary>
    Task<SavedTaskViewDto?> SaveViewAsync(Guid actorUserId, SaveTaskViewRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteViewAsync(Guid actorUserId, Guid viewId, CancellationToken cancellationToken);

    /// <summary>Null when the reader may not use this department.</summary>
    Task<TaskColumnLimitsDto?> GetLimitsAsync(Guid actorUserId, long departmentId, CancellationToken cancellationToken);
    Task<TaskCommandResult> SetLimitAsync(Guid actorUserId, SetTaskColumnLimitRequest request, CancellationToken cancellationToken);
}

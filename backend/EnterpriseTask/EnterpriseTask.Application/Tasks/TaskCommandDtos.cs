using System.ComponentModel.DataAnnotations;

namespace EnterpriseTask.Application.Tasks;

public sealed record CreateTaskRequest(
    [Required, StringLength(300)] string Title,
    string? Description,
    string? TaskType,
    Guid? ProjectId,
    Guid? ParentTaskId,
    long? DepartmentId,
    Guid? AssigneeId,
    long? PriorityId,
    DateOnly? StartDate,
    DateOnly? DueDate,
    decimal? EstimatedHours,
    string? Source,
    string? UrgencyLevel,
    string? SecurityLevel,
    Guid[]? CollaboratorIds,
    Guid[]? WatcherIds,
    string[]? Tags) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate is not null && DueDate is not null && DueDate < StartDate)
            yield return new ValidationResult("Due date must not precede start date.", [nameof(DueDate)]);
        if (EstimatedHours < 0) yield return new ValidationResult("Hours must be nonnegative.", [nameof(EstimatedHours)]);
    }
}

public sealed record UpdateTaskRequest(
    [Required, StringLength(300)] string Title,
    string? Description,
    string? TaskType,
    Guid? ProjectId,
    Guid? ParentTaskId,
    long? DepartmentId,
    Guid? AssigneeId,
    [Required] long? StatusId,
    long? PriorityId,
    DateOnly? StartDate,
    DateOnly? DueDate,
    [Range(0, 100)] int Progress,
    [Range(0, double.MaxValue)] decimal? EstimatedHours,
    [Range(0, double.MaxValue)] decimal? ActualHours,
    string? Source,
    string? UrgencyLevel,
    string? SecurityLevel,
    Guid[]? CollaboratorIds,
    Guid[]? WatcherIds,
    string[]? Tags,
    [Required] long? ExpectedRevision = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate is not null && DueDate is not null && DueDate < StartDate)
            yield return new ValidationResult("Due date must not precede start date.", [nameof(DueDate)]);
    }
}

/// <summary>Moves only the deadline, so nothing else in the task is written again.</summary>
public sealed record SetTaskDueDateRequest([Required] DateOnly? DueDate, [Required] long? ExpectedRevision);

public sealed record UpdateTaskStatusRequest(long StatusId, string? Note);

public sealed record AddTaskCommentRequest([Required, StringLength(10000)] string Content,
    bool IsInternal = false, Guid? ParentCommentId = null, [MaxLength(50)] Guid[]? MentionedUserIds = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (string.IsNullOrWhiteSpace(Content)) yield return new("Nội dung không được để trống.", [nameof(Content)]);
        if (MentionedUserIds?.Contains(Guid.Empty) == true) yield return new("Người được nhắc không hợp lệ.", [nameof(MentionedUserIds)]);
    }
}

public sealed record TransferTaskAssigneeRequest(Guid AssigneeId, string? Reason);

public sealed record DuplicateTaskRequest([StringLength(300)] string? Title, bool ResetPeople, bool ResetAttachments = true);

public sealed record CreateTaskExtensionRequest(DateOnly RequestedDueDate, string Reason);

public sealed record ReviewTaskExtensionRequest(bool Approved, string? ReviewNote);

public sealed record CreateSubTaskRequest([Required, StringLength(300)] string Title, Guid? AssigneeId, DateOnly? DueDate, [Range(0, 100)] int? Progress);

public sealed record UpdateSubTaskRequest(
    [StringLength(300, MinimumLength=1)] string? Title, Guid? AssigneeId, DateOnly? DueDate,
    [Range(0,100)] int? Progress, bool? Done, bool ClearAssignee=false, bool ClearDueDate=false) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if(Title is not null && string.IsNullOrWhiteSpace(Title)) yield return new("Title must not be blank.",[nameof(Title)]);
        if(ClearAssignee && AssigneeId is not null) yield return new("Conflicting assignee fields.",[nameof(AssigneeId)]);
        if(ClearDueDate && DueDate is not null) yield return new("Conflicting due-date fields.",[nameof(DueDate)]);
        if(Progress is not null && Done is not null && Done != (Progress==100)) yield return new("Progress and completion disagree.",[nameof(Done)]);
    }
}

public sealed record SetTaskProgressModeRequest(bool AutoSync, [Required] long? ExpectedRevision);

public enum TaskCommandResult
{
    Success,
    NotFound,
    Forbidden,
    Conflict
}

public sealed record TaskCreateResult(TaskCommandResult Result, Guid? Id = null);

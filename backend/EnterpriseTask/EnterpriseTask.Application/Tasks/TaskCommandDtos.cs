namespace EnterpriseTask.Application.Tasks;

public sealed record CreateTaskRequest(
    string Title,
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
    string[]? Tags);

public sealed record UpdateTaskRequest(
    string Title,
    string? Description,
    string? TaskType,
    Guid? ProjectId,
    Guid? ParentTaskId,
    long? DepartmentId,
    Guid? AssigneeId,
    long? StatusId,
    long? PriorityId,
    DateOnly? StartDate,
    DateOnly? DueDate,
    int Progress,
    decimal? EstimatedHours,
    decimal? ActualHours,
    string? Source,
    string? UrgencyLevel,
    string? SecurityLevel,
    Guid[]? CollaboratorIds,
    Guid[]? WatcherIds,
    string[]? Tags,
    bool ConfirmCompleteSubtasks = false);

public sealed record UpdateTaskStatusRequest(long StatusId, string? Note);

public sealed record AddTaskCommentRequest(string Content);

public sealed record TransferTaskAssigneeRequest(Guid AssigneeId, string? Reason);

public sealed record DuplicateTaskRequest(string? Title, bool ResetPeople, bool ResetAttachments);

public sealed record ArchiveTaskRequest(string? Reason);

public sealed record CreateTaskExtensionRequest(DateOnly RequestedDueDate, string Reason);

public sealed record ReviewTaskExtensionRequest(bool Approved, string? ReviewNote);

public sealed record CreateSubTaskRequest(string Title, Guid? AssigneeId, DateOnly? DueDate, int? Progress);

public sealed record UpdateSubTaskRequest(string? Title, Guid? AssigneeId, DateOnly? DueDate, int? Progress, bool? Done);

public enum TaskCommandResult
{
    Success,
    NotFound,
    Forbidden,
    Conflict
}

public sealed record TaskCreateResult(TaskCommandResult Result, Guid? Id = null);

public sealed record TaskDuplicateResult(TaskCommandResult Result, Guid? Id = null, TaskDto? Task = null);

public sealed record TaskSubTaskMutationResult(TaskCommandResult Result, Guid? Id = null, TaskDto? Task = null);

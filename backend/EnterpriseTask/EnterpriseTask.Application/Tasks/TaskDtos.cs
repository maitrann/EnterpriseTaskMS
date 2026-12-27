using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Tasks;

public sealed record TaskDto(
    Guid Id,
    string Code,
    Guid? ProjectId,
    Guid? ParentTaskId,
    string Title,
    string? Description,
    string? TaskType,
    long? DepartmentId,
    long? StatusId,
    long? PriorityId,
    string? UrgencyLevel,
    string? SecurityLevel,
    Guid? ReporterId,
    Guid? AssigneeId,
    Guid[] CollaboratorIds,
    Guid[] WatcherIds,
    DateOnly? StartDate,
    DateOnly? DueDate,
    int Progress,
    string? Source,
    string[] AttachmentNames,
    string[] Tags,
    string[] ProcessingNotes,
    TaskExtensionRequestDto[] ExtensionRequests,
    SubTaskDto[] Subtasks,
    bool SubtaskProgressAutoSync,
    bool ParentCompletionSuggested,
    decimal? EstimatedHours,
    decimal? ActualHours,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    long Revision = 0,
    // What the reader may do with this task; same rules as the command endpoints.
    bool CanUpdate = false,
    bool CanEdit = false,
    bool CanChangeDeadline = false,
    // Names of the people on this task, also for readers who may not browse the staff list.
    IReadOnlyList<TaskMemberOptionDto>? People = null,
    // Unfinished work this task waits for, including work the reader cannot open.
    int BlockedByCount = 0);

public sealed record SubTaskDto(
    Guid Id,
    Guid TaskId,
    string Title,
    Guid? AssigneeId,
    string Status,
    DateOnly? DueDate,
    int Progress,
    bool Done,
    long CreatedAt,
    long? UpdatedAt,
    long? CompletedAt,
    int Order);

public sealed record TaskExtensionRequestDto(
    Guid Id,
    DateOnly RequestedDueDate,
    string Reason,
    string Status,
    Guid? RequestedByUserId,
    DateTimeOffset RequestedAt,
    Guid? ReviewedByUserId,
    DateTimeOffset? ReviewedAt,
    string? ReviewNote);

public sealed record TaskActivityDto(
    Guid Id,
    Guid TaskId,
    Guid? UserId,
    string? ActionType,
    string? OldValue,
    string? NewValue,
    DateTimeOffset CreatedAt,
    Guid? CommentId = null);

public sealed record TaskMemberOptionDto(Guid Id, string Label, string Role, long? DepartmentId, string? DepartmentName = null);

public sealed record TaskDepartmentOptionDto(long Id, string Label);

public sealed record TaskFormOptionsDto(
    IReadOnlyList<OptionDto<string>> TaskTypes,
    IReadOnlyList<TaskDepartmentOptionDto> Departments,
    IReadOnlyList<TaskMemberOptionDto> Users,
    IReadOnlyList<OptionDto<long>> Priorities,
    IReadOnlyList<OptionDto<string>> UrgencyLevels,
    IReadOnlyList<OptionDto<string>> SecurityLevels,
    IReadOnlyList<OptionDto<string>> Sources,
    TaskPermissionsDto Permissions,
    IReadOnlyList<string> Tags);

public sealed record TaskDependencyDto(Guid Id, string Code, string Title, long? StatusId, DateOnly? DueDate, bool Finished);

/// <summary>What a task waits for and what waits for it. Hidden = unfinished predecessors the reader may not open: counted, never named.</summary>
public sealed record TaskDependenciesDto(IReadOnlyList<TaskDependencyDto> WaitsFor, IReadOnlyList<TaskDependencyDto> Blocks, int HiddenUnfinished, bool CanChange);

public sealed record AddTaskDependencyRequest([property: System.ComponentModel.DataAnnotations.Required] Guid? DependsOnId);

public sealed record TaskPermissionsDto(bool CanCreate, bool CanAssign, bool CanClose, bool CanReopen);

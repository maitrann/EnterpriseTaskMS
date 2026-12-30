using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Tasks;

public interface ITaskQueries
{
    Task<TaskCommentPageDto?> GetCommentsAsync(Guid actorUserId, Guid taskId, TaskCommentPageQuery query, CancellationToken cancellationToken);
    Task<TaskCommentDto?> GetCommentAsync(Guid actorUserId, Guid taskId, Guid commentId, CancellationToken cancellationToken);
    Task<ListPage<TaskCommentUserDto>?> GetMentionCandidatesAsync(Guid actorUserId, Guid taskId, TaskMentionCandidateQuery query, CancellationToken cancellationToken);
    Task<ListPage<TaskDto>> GetTaskPageAsync(Guid actorUserId, TaskListQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<TaskDto>> GetTasksAsync(Guid actorUserId, CancellationToken cancellationToken);

    Task<TaskDto?> GetTaskAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskActivityDto>> GetActivitiesAsync(Guid actorUserId, CancellationToken cancellationToken, Guid? taskId = null);

    Task<TaskDependenciesDto?> GetDependenciesAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken);

    Task<TaskFormOptionsDto> GetFormOptionsAsync(Guid actorUserId, CancellationToken cancellationToken);
}

public interface ITaskCommands
{
    Task<TaskCommandResult> SetProgressModeAsync(Guid actorUserId, Guid taskId, SetTaskProgressModeRequest request, CancellationToken cancellationToken);
    Task<TaskCommandResult> UpdateCommentAsync(Guid actorUserId, Guid taskId, Guid commentId, UpdateTaskCommentRequest request, CancellationToken cancellationToken);
    Task<TaskCommandResult> DeleteCommentAsync(Guid actorUserId, Guid taskId, Guid commentId, CancellationToken cancellationToken);
    Task<TaskCommandResult> ArchiveAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken);
    /// <summary>Whether a person, project, department or priority of the request does not exist, is inactive or is out of reach.</summary>
    Task<bool> HasInvalidReferencesAsync(Guid actorUserId, CreateTaskRequest request, CancellationToken cancellationToken);
    Task<TaskCreateResult> CreateAsync(Guid actorUserId, CreateTaskRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> UpdateAsync(Guid actorUserId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> SetDueDateAsync(Guid actorUserId, Guid taskId, SetTaskDueDateRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> UpdateStatusAsync(Guid actorUserId, Guid taskId, UpdateTaskStatusRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> TransferAssigneeAsync(Guid actorUserId, Guid taskId, TransferTaskAssigneeRequest request, CancellationToken cancellationToken);

    Task<TaskCreateResult> DuplicateAsync(Guid actorUserId, Guid taskId, DuplicateTaskRequest request, CancellationToken cancellationToken);

    Task<TaskCreateResult> AddCommentAsync(Guid actorUserId, Guid taskId, AddTaskCommentRequest request, CancellationToken cancellationToken);

    Task<TaskCreateResult> RequestExtensionAsync(Guid actorUserId, Guid taskId, CreateTaskExtensionRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> ReviewExtensionAsync(Guid actorUserId, Guid taskId, Guid requestId, ReviewTaskExtensionRequest request, CancellationToken cancellationToken);

    Task<TaskCreateResult> CreateSubTaskAsync(Guid actorUserId, Guid taskId, CreateSubTaskRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> UpdateSubTaskAsync(Guid actorUserId, Guid taskId, Guid subTaskId, UpdateSubTaskRequest request, CancellationToken cancellationToken);

    Task<TaskCommandResult> AddDependencyAsync(Guid actorUserId, Guid taskId, Guid dependsOnId, CancellationToken cancellationToken);

    Task<TaskCommandResult> RemoveDependencyAsync(Guid actorUserId, Guid taskId, Guid dependsOnId, CancellationToken cancellationToken);

    Task<TaskCommandResult> DeleteSubTaskAsync(Guid actorUserId, Guid taskId, Guid subTaskId, CancellationToken cancellationToken);
}

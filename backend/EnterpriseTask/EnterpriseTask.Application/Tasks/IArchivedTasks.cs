using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Tasks;

public sealed record ArchivedTaskDto(Guid Id, string Code, string Title, string? DepartmentName, long? StatusId, string? AssigneeName, DateTimeOffset ArchivedAt, string? ArchivedByName);

public enum RestoreTaskOutcome { Restored, NotFound, Forbidden, ParentArchived, ProjectEnded, DepartmentInactive }

/// <summary>Archived tasks are hidden everywhere else. Whoever may archive sees them here and brings them back.</summary>
public interface IArchivedTasks
{
    /// <summary>Null when the reader may not archive.</summary>
    Task<ListPage<ArchivedTaskDto>?> GetAsync(UserScope scope, ScopedListQuery query, CancellationToken cancellationToken);
    Task<RestoreTaskOutcome> RestoreAsync(UserScope scope, Guid taskId, CancellationToken cancellationToken);
}

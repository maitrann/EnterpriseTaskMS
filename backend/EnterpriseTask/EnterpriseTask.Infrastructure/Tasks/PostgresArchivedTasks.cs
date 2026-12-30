using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed class PostgresArchivedTasks(ApplicationDbContext dbContext, ITaskAccessReader access) : PostgresCommandBase(dbContext), IArchivedTasks
{
    private async Task<bool> IsAllowedAsync(UserScope scope, CancellationToken cancellationToken)
        => scope.CanSeeAllData && await access.HasPermissionAsync(scope.UserId, "task.archive", cancellationToken);

    public async Task<ListPage<ArchivedTaskDto>?> GetAsync(UserScope scope, ScopedListQuery query, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(scope, cancellationToken)) return null;
        var where = $"t.archived_at IS NOT NULL AND (@search::text IS NULL OR {ListQuerySql.Fold("t.title")} LIKE @search ESCAPE '\\' OR {ListQuerySql.Fold("t.code")} LIKE @search ESCAPE '\\')";
        (string, object?)[] parameters = [("@search", ListQuerySql.Search(query.Search)), ("@take", query.PageSize), ("@skip", ((long)query.Page - 1) * query.PageSize)];
        var total = (await QueryAsync($"SELECT count(*) FROM tasks t WHERE {where};", reader => reader.GetInt64(0), parameters, cancellationToken))[0];
        var items = await QueryAsync(
            $"""
            SELECT t.id, t.code, t.title, d.name AS department_name, t.status_id, t.archived_at, by_user.full_name AS archived_by_name,
                   (SELECT p.full_name FROM task_assignments a JOIN profiles p ON p.id = a.user_id WHERE a.task_id = t.id AND a.assignment_type = 'assignee' LIMIT 1) AS assignee_name
            FROM tasks t LEFT JOIN departments d ON d.id = t.department_id LEFT JOIN profiles by_user ON by_user.id = t.archived_by
            WHERE {where} ORDER BY t.archived_at DESC, t.id LIMIT @take OFFSET @skip;
            """,
            reader => new ArchivedTaskDto(reader.GetGuidValue("id"), reader.GetStringValue("code"), reader.GetStringValue("title"), reader.GetNullableString("department_name"),
                reader.GetNullableInt64("status_id"), reader.GetNullableString("assignee_name"), reader.GetDateTimeOffsetValue("archived_at"), reader.GetNullableString("archived_by_name")),
            parameters, cancellationToken);
        return new(items, total, query.Page, query.PageSize);
    }

    public Task<RestoreTaskOutcome> RestoreAsync(UserScope scope, Guid taskId, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(async () =>
        {
            if (!await IsAllowedAsync(scope, cancellationToken)) return RestoreTaskOutcome.Forbidden;
            // The lock of the task and project commands: the parent, project and department cannot change underneath.
            await ExecuteAsync("SELECT pg_advisory_xact_lock(7312404);", [], cancellationToken);
            var found = await QueryAsync(
                $"""
                SELECT coalesce(parent.archived_at IS NOT NULL, false) AS parent_archived,
                       coalesce({TaskMetricSql.Open} AND pr.status IN ('completed', 'cancelled'), false) AS project_ended,
                       coalesce({TaskMetricSql.Open} AND NOT d.is_active, false) AS department_inactive
                FROM tasks t LEFT JOIN task_statuses ts ON ts.id = t.status_id LEFT JOIN tasks parent ON parent.id = t.parent_task_id
                LEFT JOIN projects pr ON pr.id = t.project_id LEFT JOIN departments d ON d.id = t.department_id
                WHERE t.id = @id AND t.archived_at IS NOT NULL;
                """,
                reader => reader.GetBooleanValue("parent_archived") ? RestoreTaskOutcome.ParentArchived
                    : reader.GetBooleanValue("project_ended") ? RestoreTaskOutcome.ProjectEnded
                    : reader.GetBooleanValue("department_inactive") ? RestoreTaskOutcome.DepartmentInactive : RestoreTaskOutcome.Restored,
                [("@id", taskId)], cancellationToken);
            if (found.Count == 0) return RestoreTaskOutcome.NotFound;
            if (found[0] == RestoreTaskOutcome.Restored)
                await ExecuteAsync(
                    """
                    UPDATE tasks SET archived_at = NULL, archived_by = NULL, updated_at = now() WHERE id = @id;
                    INSERT INTO audit_logs(actor_id, action, entity_name, entity_id, new_value) VALUES (@actor, 'task.restored', 'task', @id::text, jsonb_build_object('archived', false));
                    """, [("@id", taskId), ("@actor", scope.UserId)], cancellationToken);
            return found[0];
        }, cancellationToken);
}

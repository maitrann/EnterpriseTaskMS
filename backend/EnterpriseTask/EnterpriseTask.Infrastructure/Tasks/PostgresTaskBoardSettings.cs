using System.Data.Common;
using System.Text.Json;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed class PostgresTaskBoardSettings(ApplicationDbContext dbContext, ITaskAccessReader taskAccessReader)
    : PostgresCommandBase(dbContext), ITaskBoardSettings
{
    public Task<IReadOnlyList<SavedTaskViewDto>> GetViewsAsync(Guid actorUserId, CancellationToken cancellationToken)
        => QueryAsync("SELECT id, name, filters::text AS filters FROM saved_task_views WHERE user_id = @actor ORDER BY created_at, id;",
            View, [("@actor", actorUserId)], cancellationToken);

    public Task<SavedTaskViewDto?> SaveViewAsync(Guid actorUserId, SaveTaskViewRequest request, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(async () =>
        {
            // One save at a time per person, so two tabs cannot both pass the maximum.
            await ExecuteAsync("SELECT pg_advisory_xact_lock(7312413, hashtext(@actor::text));", [("@actor", actorUserId)], cancellationToken);
            var name = request.Name!.Trim();
            return (await QueryAsync(
                """
                INSERT INTO saved_task_views(user_id, name, name_key, filters)
                SELECT @actor, @name, @key, @filters::jsonb
                WHERE (SELECT count(*) FROM saved_task_views WHERE user_id = @actor AND name_key <> @key) < @max
                ON CONFLICT (user_id, name_key) DO UPDATE SET name = excluded.name, filters = excluded.filters
                RETURNING id, name, filters::text AS filters;
                """,
                View, [("@actor", actorUserId), ("@name", name), ("@key", name.ToLowerInvariant()), ("@filters", JsonSerializer.Serialize(request.Filters)), ("@max", ITaskBoardSettings.MaxViews)],
                cancellationToken)).FirstOrDefault();
        }, cancellationToken);

    public async Task<bool> DeleteViewAsync(Guid actorUserId, Guid viewId, CancellationToken cancellationToken)
        => await ExecuteAsync("DELETE FROM saved_task_views WHERE id = @id AND user_id = @actor;", [("@id", viewId), ("@actor", actorUserId)], cancellationToken) > 0;

    public async Task<TaskColumnLimitsDto?> GetLimitsAsync(Guid actorUserId, long departmentId, CancellationToken cancellationToken)
    {
        if (!await taskAccessReader.CanUseDepartmentAsync(actorUserId, departmentId, cancellationToken)) return null;
        var limits = await QueryAsync(
            $"""
            SELECT l.status_id, l.max_tasks,
                   (SELECT count(*)::int FROM tasks t WHERE t.department_id = l.department_id AND t.status_id = l.status_id AND {PostgresTaskQueries.ScopeSql}) AS current
            FROM task_column_limits l WHERE l.department_id = @department ORDER BY l.status_id;
            """,
            reader => new TaskColumnLimitDto(reader.GetInt64Value("status_id"), reader.GetInt32Value("max_tasks"), reader.GetInt32Value("current")),
            [("@actorUserId", actorUserId), ("@department", departmentId)], cancellationToken);
        return new(await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken), limits);
    }

    // Whoever hands out a department's work decides how much of it runs at once.
    public async Task<TaskCommandResult> SetLimitAsync(Guid actorUserId, SetTaskColumnLimitRequest request, CancellationToken cancellationToken)
    {
        if (!await taskAccessReader.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken)
            || !await taskAccessReader.CanUseDepartmentAsync(actorUserId, request.DepartmentId, cancellationToken)) return TaskCommandResult.Forbidden;
        IReadOnlyList<(string, object?)> parameters =
            [("@department", request.DepartmentId), ("@status", request.StatusId), ("@max", request.MaxTasks), ("@actor", actorUserId)];
        return await ExecuteInTransactionAsync(async () =>
        {
            if (!await ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM departments WHERE id = @department);", parameters, cancellationToken)) return TaskCommandResult.NotFound;
            await ExecuteAsync(
                """
                INSERT INTO audit_logs(actor_id, action, entity_name, entity_id, old_value, new_value, department_id)
                SELECT @actor, 'department.column_limit_changed', 'department', @department::text,
                       jsonb_build_object('status_id', @status::bigint, 'maxTasks', o.max_tasks), jsonb_build_object('status_id', @status::bigint, 'maxTasks', @max::int), @department
                FROM (SELECT 1) one LEFT JOIN task_column_limits o ON o.department_id = @department AND o.status_id = @status
                WHERE o.max_tasks IS DISTINCT FROM @max::int;
                """, parameters, cancellationToken);
            await ExecuteAsync(request.MaxTasks is null
                ? "DELETE FROM task_column_limits WHERE department_id = @department AND status_id = @status;"
                : """
                  INSERT INTO task_column_limits(department_id, status_id, max_tasks, updated_by) VALUES (@department, @status, @max, @actor)
                  ON CONFLICT (department_id, status_id) DO UPDATE SET max_tasks = excluded.max_tasks, updated_by = excluded.updated_by, updated_at = now();
                  """, parameters, cancellationToken);
            return TaskCommandResult.Success;
        }, cancellationToken);
    }

    private static SavedTaskViewDto View(DbDataReader reader)
        => new(reader.GetGuidValue("id"), reader.GetStringValue("name"), JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetStringValue("filters"))!);
}

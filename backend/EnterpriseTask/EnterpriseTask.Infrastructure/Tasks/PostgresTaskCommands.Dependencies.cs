using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskCommands
{
    public Task<TaskCommandResult> AddDependencyAsync(Guid actorUserId, Guid taskId, Guid dependsOnId, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, async () =>
        {
            var allowed = await CanPlanAsync(actorUserId, taskId, cancellationToken);
            if (allowed != TaskCommandResult.Success) return allowed;
            // Same answer for a missing task and one the actor may not see.
            if (!await taskAccessReader.CanAccessTaskAsync(actorUserId, dependsOnId, cancellationToken)) return TaskCommandResult.NotFound;
            // A circle or a link to itself is refused by the database (23514), reported as a conflict.
            await ExecuteAsync(
                "INSERT INTO task_dependencies(task_id, depends_on_id, created_by) VALUES (@id, @other, @actor) ON CONFLICT DO NOTHING;",
                [("@id", taskId), ("@other", dependsOnId), ("@actor", actorUserId)], cancellationToken);
            return TaskCommandResult.Success;
        }, cancellationToken);

    public Task<TaskCommandResult> RemoveDependencyAsync(Guid actorUserId, Guid taskId, Guid dependsOnId, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, async () =>
        {
            var allowed = await CanPlanAsync(actorUserId, taskId, cancellationToken);
            if (allowed != TaskCommandResult.Success) return allowed;
            var affected = await ExecuteAsync("DELETE FROM task_dependencies WHERE task_id = @id AND depends_on_id = @other;",
                [("@id", taskId), ("@other", dependsOnId)], cancellationToken);
            return affected > 0 ? TaskCommandResult.Success : TaskCommandResult.NotFound;
        }, cancellationToken);

    // The order of work belongs to whoever sets its deadline; otherwise an assignee could drop the link and finish early.
    private async Task<TaskCommandResult> CanPlanAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
    {
        var access = await taskAccessReader.GetTaskAccessAsync(actorUserId, taskId, PermissionCodes.TaskUpdate, cancellationToken);
        if (!access.Exists) return TaskCommandResult.NotFound;
        if (!access.CanAccess || !access.HasPermission || !await CanChangeDeadlineAsync(actorUserId, taskId, cancellationToken)) return TaskCommandResult.Forbidden;
        return await ExecuteScalarAsync<bool>($"SELECT {PostgresTaskQueries.FinishedSql("t")} FROM tasks t WHERE t.id = @id;", [("@id", taskId)], cancellationToken)
            ? TaskCommandResult.Conflict : TaskCommandResult.Success;
    }
}
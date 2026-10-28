using EnterpriseTask.Application.Tasks;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskCommands
{
    private async Task<TaskCreateResult> AddCommentCoreAsync(Guid actorUserId, Guid taskId, AddTaskCommentRequest request, CancellationToken token)
    {
        if (!await taskAccessReader.CanAccessTaskAsync(actorUserId, taskId, token))
            return new(TaskCommandResult.NotFound);
        if (!await taskAccessReader.HasPermissionAsync(actorUserId, "comment.create", token))
            return new(TaskCommandResult.Forbidden);
        if (request.IsInternal && !await ExecuteScalarAsync<bool>(
            "SELECT public.can_view_task_internal_as(@actor,@task);", [("@actor",actorUserId),("@task",taskId)], token))
            return new(TaskCommandResult.Forbidden);
        // DB triggers own the audit/activity event in this same transaction.
        var id = await ExecuteScalarAsync<Guid>("""
            INSERT INTO task_comments(task_id,user_id,content,is_internal)
            VALUES(@task,@actor,@content,@internal) RETURNING id;
            """, [("@task",taskId),("@actor",actorUserId),("@content",request.Content),("@internal",request.IsInternal)], token);
        return new(TaskCommandResult.Success,id);
    }
}

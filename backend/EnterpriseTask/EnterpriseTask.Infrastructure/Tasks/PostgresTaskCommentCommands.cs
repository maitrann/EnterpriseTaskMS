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
        if (request.ParentCommentId is {} parent && !await ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM task_comments c WHERE c.id=@parent AND c.task_id=@task
              AND c.is_internal=@internal AND public.can_read_task_comment_as(@actor,c.id));
            """, [("@parent",parent),("@task",taskId),("@internal",request.IsInternal),("@actor",actorUserId)], token))
            return new(TaskCommandResult.Conflict);
        var recipients = (request.MentionedUserIds ?? []).Distinct().ToArray();
        foreach (var recipient in recipients)
        {
            if (!await ExecuteScalarAsync<bool>("""
                SELECT public.can_access_task_as(@recipient,@task)
                  AND (NOT @internal OR public.can_view_task_internal_as(@recipient,@task));
                """, [("@recipient",recipient),("@task",taskId),("@internal",request.IsInternal)], token))
                return new(TaskCommandResult.Conflict);
        }
        // Validate every recipient before writing. Any trigger/event failure rolls back everything.
        var id = await ExecuteScalarAsync<Guid>("""
            INSERT INTO task_comments(task_id,user_id,content,is_internal,parent_comment_id)
            VALUES(@task,@actor,@content,@internal,@parent) RETURNING id;
            """, [("@task",taskId),("@actor",actorUserId),("@content",request.Content),
                 ("@internal",request.IsInternal),("@parent",request.ParentCommentId)], token);
        foreach (var recipient in recipients)
            await ExecuteAsync("""
                INSERT INTO task_comment_mentions(comment_id,mentioned_user_id) VALUES(@id,@recipient)
                ON CONFLICT DO NOTHING;
                """, [("@id",id),("@recipient",recipient)], token);
        return new(TaskCommandResult.Success,id);
    }
}

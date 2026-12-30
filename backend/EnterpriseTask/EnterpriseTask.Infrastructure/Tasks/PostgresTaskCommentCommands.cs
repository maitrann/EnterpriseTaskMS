using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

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
              AND c.is_internal=@internal AND c.deleted_at IS NULL AND public.can_read_task_comment_as(@actor,c.id));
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

    private async Task<(Guid? Author, bool Deleted, bool IsInternal)?> CommentAsync(Guid actor, Guid task, Guid comment, CancellationToken token)
        => (await QueryAsync("""
            SELECT c.user_id,c.deleted_at IS NOT NULL AS deleted,c.is_internal FROM task_comments c
            WHERE c.id=@id AND c.task_id=@task AND public.can_read_task_comment_as(@actor,c.id);
            """, r => (r.GetNullableGuid("user_id"),r.GetBooleanValue("deleted"),r.GetBooleanValue("is_internal")),
            [("@id",comment),("@task",task),("@actor",actor)], token)).Cast<(Guid?,bool,bool)?>().SingleOrDefault();

    /// <summary>Only the author changes the words. Newly named people are told; names taken out lose the mention.</summary>
    public Task<TaskCommandResult> UpdateCommentAsync(Guid actorUserId, Guid taskId, Guid commentId, UpdateTaskCommentRequest request, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, async () =>
        {
            var comment = await CommentAsync(actorUserId, taskId, commentId, cancellationToken);
            if (comment is null) return TaskCommandResult.NotFound;
            if (comment.Value.Author != actorUserId || !await taskAccessReader.HasPermissionAsync(actorUserId, "comment.create", cancellationToken)) return TaskCommandResult.Forbidden;
            if (comment.Value.Deleted || string.IsNullOrWhiteSpace(request.Content)) return TaskCommandResult.Conflict;
            var recipients = (request.MentionedUserIds ?? []).Distinct().ToArray();
            // The mention trigger refuses anyone who cannot read the comment, which undoes the whole edit.
            await ExecuteAsync("""
                WITH changed AS (UPDATE task_comments SET content=@content,edited_at=now() WHERE id=@id AND content<>@content RETURNING id)
                INSERT INTO audit_logs(actor_id,action,entity_name,entity_id,new_value,task_id)
                SELECT @actor,'task.comment_edited','task_comment',id::text,jsonb_build_object('taskId',@task,'isInternal',@internal),@task FROM changed;
                DELETE FROM task_comment_mentions WHERE comment_id=@id AND mentioned_user_id<>ALL(@recipients);
                INSERT INTO task_comment_mentions(comment_id,mentioned_user_id)
                SELECT @id,person FROM unnest(@recipients) person
                WHERE NOT EXISTS(SELECT 1 FROM task_comment_mentions WHERE comment_id=@id AND mentioned_user_id=person);
                """, [("@id",commentId),("@task",taskId),("@actor",actorUserId),("@content",request.Content),("@internal",comment.Value.IsInternal),("@recipients",recipients)], cancellationToken);
            return TaskCommandResult.Success;
        }, cancellationToken);

    /// <summary>By the author, or an administrator. The text is erased; the row stays for its replies.</summary>
    public Task<TaskCommandResult> DeleteCommentAsync(Guid actorUserId, Guid taskId, Guid commentId, CancellationToken cancellationToken)
        => ExecuteTaskAsync(actorUserId, async () =>
        {
            var comment = await CommentAsync(actorUserId, taskId, commentId, cancellationToken);
            if (comment is null) return TaskCommandResult.NotFound;
            if (comment.Value.Author != actorUserId && !await ExecuteScalarAsync<bool>(
                    "SELECT EXISTS(SELECT 1 FROM user_roles ur JOIN roles r ON r.id=ur.role_id WHERE ur.user_id=@actor AND r.code='admin');", [("@actor",actorUserId)], cancellationToken))
                return TaskCommandResult.Forbidden;
            if (comment.Value.Deleted) return TaskCommandResult.Success;
            await ExecuteAsync("""
                UPDATE task_comments SET content='',deleted_at=now(),deleted_by=@actor WHERE id=@id;
                DELETE FROM task_comment_mentions WHERE comment_id=@id;
                INSERT INTO audit_logs(actor_id,action,entity_name,entity_id,new_value,task_id)
                VALUES(@actor,'task.comment_deleted','task_comment',@id::text,jsonb_build_object('taskId',@task,'isInternal',@internal),@task);
                """, [("@id",commentId),("@task",taskId),("@actor",actorUserId),("@internal",comment.Value.IsInternal)], cancellationToken);
            return TaskCommandResult.Success;
        }, cancellationToken);
}

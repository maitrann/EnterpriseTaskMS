using System.Data;
using System.Text.Json;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskQueries
{
    private const string CommentColumns = """
        SELECT c.id,c.task_id,c.user_id,p.full_name AS author_name,c.content,c.created_at,c.is_internal,c.parent_comment_id,c.edited_at,c.deleted_at IS NOT NULL AS is_deleted,
          coalesce(c.deleted_at IS NULL AND c.user_id=@actor,false) AS can_edit,
          c.deleted_at IS NULL AND (coalesce(c.user_id=@actor,false)
            OR EXISTS(SELECT 1 FROM user_roles ur JOIN roles ro ON ro.id=ur.role_id WHERE ur.user_id=@actor AND ro.code='admin')) AS can_delete,
          coalesce((SELECT json_agg(json_build_object('Id',m.mentioned_user_id,'Name',mp.full_name) ORDER BY m.mentioned_user_id)
            FROM task_comment_mentions m LEFT JOIN profiles mp ON mp.id=m.mentioned_user_id WHERE m.comment_id=c.id),'[]')::text AS mentions
        FROM task_comments c LEFT JOIN profiles p ON p.id=c.user_id
        """;
    private static TaskCommentDto MapComment(System.Data.Common.DbDataReader r) => new(
        r.GetGuidValue("id"),r.GetGuidValue("task_id"),r.GetNullableGuid("user_id"),r.GetNullableString("author_name"),
        r.GetStringValue("content"),r.GetDateTimeOffsetValue("created_at"),r.GetBooleanValue("is_internal"),r.GetNullableGuid("parent_comment_id"),
        JsonSerializer.Deserialize<TaskCommentUserDto[]>(r.GetStringValue("mentions")) ?? [],
        r.GetNullableDateTimeOffset("edited_at"),r.GetBooleanValue("is_deleted"),r.GetBooleanValue("can_edit"),r.GetBooleanValue("can_delete"));

    public async Task<TaskCommentPageDto?> GetCommentsAsync(Guid actorUserId, Guid taskId, TaskCommentPageQuery query, CancellationToken token)
    {
        await using var tx=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,token);
        var permissions=await QueryAsync("""
            SELECT public.can_access_task_as(@actor,@task) AS access,
             public.can_view_task_internal_as(@actor,@task) AS internal,
             EXISTS(SELECT 1 FROM user_roles ur JOIN role_permissions rp ON rp.role_id=ur.role_id
               JOIN permissions p ON p.id=rp.permission_id WHERE ur.user_id=@actor AND p.code='comment.create') AS write;
            """, r=>(Access:r.GetBooleanValue("access"),Internal:r.GetBooleanValue("internal"),Write:r.GetBooleanValue("write")),
            [("@actor",actorUserId),("@task",taskId)],token);
        var permission=permissions.Single();
        if(!permission.Access) return null;
        var parameters=new (string Name,object? Value)[]{("@actor",actorUserId),("@task",taskId),("@take",query.PageSize),("@skip",((long)query.Page-1)*query.PageSize)};
        const string predicate="""
            c.task_id=@task AND public.can_read_task_comment_as(@actor,c.id)
            AND (c.deleted_at IS NULL OR EXISTS(SELECT 1 FROM task_comments reply WHERE reply.parent_comment_id=c.id AND reply.deleted_at IS NULL))
            """;
        var count=(await QueryAsync($"SELECT count(*) AS total FROM task_comments c WHERE {predicate};",r=>r.GetInt64Value("total"),parameters,token)).Single();
        var items=await QueryAsync(CommentColumns+$" WHERE {predicate} ORDER BY c.created_at DESC,c.id DESC LIMIT @take OFFSET @skip;",MapComment,parameters,token);
        await tx.CommitAsync(token);
        return new(items,count,query.Page,query.PageSize,permission.Write,permission.Write && permission.Internal);
    }
    public async Task<TaskCommentDto?> GetCommentAsync(Guid actorUserId, Guid taskId, Guid commentId, CancellationToken token)
        => (await QueryAsync(CommentColumns+" WHERE c.task_id=@task AND c.id=@id AND public.can_read_task_comment_as(@actor,c.id);",
            MapComment,[("@actor",actorUserId),("@task",taskId),("@id",commentId)],token)).SingleOrDefault();

    public async Task<ListPage<TaskCommentUserDto>?> GetMentionCandidatesAsync(Guid actorUserId, Guid taskId, TaskMentionCandidateQuery query, CancellationToken token)
    {
        await using var tx=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,token);
        var access=(await QueryAsync("SELECT public.can_access_task_as(@actor,@task) AS access;",r=>r.GetBooleanValue("access"),[("@actor",actorUserId),("@task",taskId)],token)).Single();
        if(!access) return null;
        // Internal eligibility also limits the picker. POST always revalidates IDs.
        const string predicate="""
            p.is_active AND public.can_access_task_as(p.id,@task)
            AND (NOT @internal OR (public.can_view_task_internal_as(@actor,@task) AND public.can_view_task_internal_as(p.id,@task)))
            AND (@search='' OR strpos(lower(coalesce(p.full_name,'')),lower(@search))>0)
            """;
        var parameters=new (string Name,object? Value)[]{("@actor",actorUserId),("@task",taskId),("@internal",query.IsInternal),
            ("@search",query.Search?.Trim() ?? ""),("@take",query.PageSize),("@skip",((long)query.Page-1)*query.PageSize)};
        var count=(await QueryAsync($"SELECT count(*) AS total FROM profiles p WHERE {predicate};",r=>r.GetInt64Value("total"),parameters,token)).Single();
        var rows=await QueryAsync($"SELECT p.id,p.full_name FROM profiles p WHERE {predicate} ORDER BY p.full_name NULLS LAST,p.id LIMIT @take OFFSET @skip;",
            r=>new TaskCommentUserDto(r.GetGuidValue("id"),r.GetNullableString("full_name")),parameters,token);
        await tx.CommitAsync(token);
        return new(rows,count,query.Page,query.PageSize);
    }
}

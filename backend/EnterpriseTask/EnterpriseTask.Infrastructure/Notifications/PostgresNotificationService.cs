using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Notifications;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Notifications;

/// <summary>
/// Read side of P2-04. Every statement is bound to the caller's user id, and comment-based
/// notifications are hidden once the caller can no longer read that comment (same rule as the
/// 0007 restrictive RLS policy). Rows are written only by database triggers (migration 0010).
/// </summary>
public sealed class PostgresNotificationService(ApplicationDbContext dbContext) : PostgresCommandBase(dbContext), INotificationService
{
    private const string Visible = """
        n.user_id = @user
        AND (n.reference_type IS DISTINCT FROM 'task_comment'
             OR public.can_read_task_comment_as(@user, public.audit_try_uuid(n.reference_id)))
        """;

    public async Task<PagedResult<NotificationDto>> GetAsync(Guid userId, NotificationQuery query, CancellationToken cancellationToken)
    {
        var sql = $"""
            WITH page AS (
              SELECT n.*, count(*) OVER () AS total_count
              FROM notifications n
              WHERE {Visible} AND (NOT @unreadOnly OR n.is_read = FALSE)
              ORDER BY n.created_at DESC, n.id DESC
              LIMIT @limit OFFSET @offset
            ), target AS (
              SELECT p.id,
                     CASE p.reference_type
                       WHEN 'task' THEN public.audit_try_uuid(p.reference_id)
                       WHEN 'task_comment' THEN (SELECT c.task_id FROM task_comments c WHERE c.id = public.audit_try_uuid(p.reference_id))
                     END AS task_id
              FROM page p
            )
            SELECT p.id, p.type::text AS type, p.title, p.reference_type, p.reference_id,
                   CASE WHEN public.can_access_task_as(@user, t.task_id) THEN t.task_id END AS task_id,
                   CASE WHEN public.can_access_task_as(@user, t.task_id) THEN tk.code END AS task_code,
                   CASE WHEN p.reference_type = 'inter_department_request' THEN public.audit_try_uuid(p.reference_id) END AS request_id,
                   p.actor_id, a.full_name AS actor_name, p.is_read, p.read_at, p.created_at, p.total_count
            FROM page p
            JOIN target t ON t.id = p.id
            LEFT JOIN tasks tk ON tk.id = t.task_id
            LEFT JOIN profiles a ON a.id = p.actor_id
            ORDER BY p.created_at DESC, p.id DESC;
            """;
        var total = 0;
        var items = await QueryAsync(sql, reader =>
        {
            total = (int)reader.GetInt64Value("total_count");
            return new NotificationDto(
                reader.GetGuidValue("id"),
                reader.GetStringValue("type"),
                reader.GetStringValue("title"),
                reader.GetNullableString("reference_type"),
                reader.GetNullableString("reference_id"),
                reader.GetNullableGuid("task_id"),
                reader.GetNullableString("task_code"),
                reader.GetNullableGuid("request_id"),
                reader.GetNullableGuid("actor_id"),
                reader.GetNullableString("actor_name"),
                reader.GetBooleanValue("is_read"),
                reader.GetNullableDateTimeOffset("read_at"),
                reader.GetDateTimeOffsetValue("created_at"));
        },
        [("@user", userId), ("@unreadOnly", query.UnreadOnly), ("@limit", query.PageSize), ("@offset", (query.Page - 1) * query.PageSize)],
        cancellationToken);

        if (items.Count == 0 && query.Page > 1)
        {
            total = await GetCountAsync(userId, query.UnreadOnly, cancellationToken);
        }

        return new PagedResult<NotificationDto>(items, query.Page, query.PageSize, total);
    }

    public Task<int> GetUnreadCountAsync(Guid userId, CancellationToken cancellationToken)
        => GetCountAsync(userId, unreadOnly: true, cancellationToken);

    public async Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken)
    {
        var sql = $"""
            UPDATE notifications n
            SET is_read = TRUE, read_at = coalesce(n.read_at, now())
            WHERE n.id = @id AND {Visible};
            """;
        return await ExecuteAsync(sql, [("@id", notificationId), ("@user", userId)], cancellationToken) == 1;
    }

    public Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var sql = $"""
            UPDATE notifications n
            SET is_read = TRUE, read_at = now()
            WHERE n.is_read = FALSE AND {Visible};
            """;
        return ExecuteAsync(sql, [("@user", userId)], cancellationToken);
    }

    private async Task<int> GetCountAsync(Guid userId, bool unreadOnly, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT count(*)::int FROM notifications n
            WHERE {Visible} AND (NOT @unreadOnly OR n.is_read = FALSE);
            """;
        return await ExecuteScalarAsync<int>(sql, [("@user", userId), ("@unreadOnly", unreadOnly)], cancellationToken);
    }
}

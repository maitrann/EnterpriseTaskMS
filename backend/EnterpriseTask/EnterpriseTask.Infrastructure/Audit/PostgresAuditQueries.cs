using System.Data.Common;
using System.Text.Json;
using EnterpriseTask.Application.Audit;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Audit;

public sealed class PostgresAuditQueries(ApplicationDbContext dbContext) : PostgresQueryBase(dbContext), IAuditQueries
{
    public async Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(Guid actorUserId, AuditLogQuery query, CancellationToken cancellationToken)
    {
        var (from, to) = query.Range();
        // Visibility uses the same SQL function as the RLS policy of migration 0009:
        // admin = every row; manager = rows of own/scoped departments; anyone else = nothing.
        const string sql = """
            SELECT a.id, a.created_at, a.actor_id, p.full_name AS actor_name, a.action, a.entity_name, a.entity_id,
                   a.task_id, a.department_id, a.related_department_id, a.correlation_id,
                   a.old_value::text AS old_value, a.new_value::text AS new_value,
                   host(a.ip_address) AS ip_address, a.user_agent,
                   count(*) OVER () AS total_count
            FROM audit_logs a
            LEFT JOIN profiles p ON p.id = a.actor_id
            WHERE public.can_read_audit_row_as(@actor, a.department_id, a.related_department_id)
              AND a.created_at >= @from AND a.created_at <= @to
              AND (@actorFilter::uuid IS NULL OR a.actor_id = @actorFilter)
              AND (@entityName::text IS NULL OR a.entity_name = @entityName)
              AND (@entityId::text IS NULL OR a.entity_id = @entityId)
              AND (@action::text IS NULL OR a.action = @action OR (@actionPrefix::text IS NOT NULL AND a.action LIKE @actionPrefix))
              AND (@taskId::uuid IS NULL OR a.task_id = @taskId)
              AND (@departmentId::bigint IS NULL OR a.department_id = @departmentId OR a.related_department_id = @departmentId)
            ORDER BY a.created_at DESC, a.id DESC
            LIMIT @limit OFFSET @offset;
            """;
        var total = 0;
        var items = await QueryAsync(sql, reader =>
        {
            total = (int)reader.GetInt64Value("total_count");
            return new AuditLogDto(
                reader.GetGuidValue("id"),
                reader.GetDateTimeOffsetValue("created_at"),
                reader.GetNullableGuid("actor_id"),
                reader.GetNullableString("actor_name"),
                reader.GetStringValue("action"),
                reader.GetStringValue("entity_name"),
                reader.GetStringValue("entity_id"),
                reader.GetNullableGuid("task_id"),
                reader.GetNullableInt64("department_id"),
                reader.GetNullableInt64("related_department_id"),
                reader.GetNullableGuid("correlation_id"),
                Json(reader, "old_value"),
                Json(reader, "new_value"),
                reader.GetNullableString("ip_address"),
                reader.GetNullableString("user_agent"));
        },
        [
            ("@actor", actorUserId), ("@from", from), ("@to", to),
            ("@actorFilter", query.ActorId), ("@entityName", Blank(query.EntityName)), ("@entityId", Blank(query.EntityId)),
            ("@action", Blank(query.Action)), ("@actionPrefix", Blank(query.Action) is { } action && action.EndsWith('.') ? EscapeLike(action) + "%" : null),
            ("@taskId", query.TaskId), ("@departmentId", query.DepartmentId),
            ("@limit", query.PageSize), ("@offset", (query.Page - 1) * query.PageSize)
        ], cancellationToken);
        return new PagedResult<AuditLogDto>(items, query.Page, query.PageSize, items.Count == 0 ? await CountAuditAsync(actorUserId, query, from, to, cancellationToken) : total);
    }

    public async Task<PagedResult<TaskTimelineEntryDto>> GetTaskTimelineAsync(Guid actorUserId, Guid taskId, TimelineQuery query, CancellationToken cancellationToken)
    {
        // Comment and mention events follow the comment visibility rule of P2-01 (internal notes).
        const string sql = """
            SELECT a.id, a.created_at, a.actor_id, p.full_name AS actor_name, a.action, a.entity_name, a.entity_id,
                   a.correlation_id, a.old_value::text AS old_value, a.new_value::text AS new_value,
                   count(*) OVER () AS total_count
            FROM audit_logs a
            LEFT JOIN profiles p ON p.id = a.actor_id
            WHERE a.task_id = @taskId
              AND (a.entity_name <> 'task_comment'
                   OR public.can_read_task_comment_as(@actor, public.audit_try_uuid(a.entity_id)))
            ORDER BY a.created_at DESC, a.id DESC
            LIMIT @limit OFFSET @offset;
            """;
        var total = 0;
        var items = await QueryAsync(sql, reader =>
        {
            total = (int)reader.GetInt64Value("total_count");
            return new TaskTimelineEntryDto(
                reader.GetGuidValue("id"),
                reader.GetDateTimeOffsetValue("created_at"),
                reader.GetNullableGuid("actor_id"),
                reader.GetNullableString("actor_name"),
                reader.GetStringValue("action"),
                reader.GetStringValue("entity_name"),
                reader.GetStringValue("entity_id"),
                reader.GetNullableGuid("correlation_id"),
                Json(reader, "old_value"),
                Json(reader, "new_value"));
        },
        [("@actor", actorUserId), ("@taskId", taskId), ("@limit", query.PageSize), ("@offset", (query.Page - 1) * query.PageSize)],
        cancellationToken);
        if (items.Count == 0 && query.Page > 1)
        {
            var count = await QueryAsync(
                """
                SELECT count(*) AS c FROM audit_logs a WHERE a.task_id = @taskId
                  AND (a.entity_name <> 'task_comment' OR public.can_read_task_comment_as(@actor, public.audit_try_uuid(a.entity_id)));
                """,
                reader => (int)reader.GetInt64Value("c"), [("@actor", actorUserId), ("@taskId", taskId)], cancellationToken);
            total = count.Single();
        }
        return new PagedResult<TaskTimelineEntryDto>(items, query.Page, query.PageSize, total);
    }

    private async Task<int> CountAuditAsync(Guid actorUserId, AuditLogQuery query, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (query.Page == 1) return 0;
        var rows = await QueryAsync(
            """
            SELECT count(*) AS c FROM audit_logs a
            WHERE public.can_read_audit_row_as(@actor, a.department_id, a.related_department_id)
              AND a.created_at >= @from AND a.created_at <= @to
              AND (@actorFilter::uuid IS NULL OR a.actor_id = @actorFilter)
              AND (@entityName::text IS NULL OR a.entity_name = @entityName)
              AND (@entityId::text IS NULL OR a.entity_id = @entityId)
              AND (@action::text IS NULL OR a.action = @action OR (@actionPrefix::text IS NOT NULL AND a.action LIKE @actionPrefix))
              AND (@taskId::uuid IS NULL OR a.task_id = @taskId)
              AND (@departmentId::bigint IS NULL OR a.department_id = @departmentId OR a.related_department_id = @departmentId);
            """,
            reader => (int)reader.GetInt64Value("c"),
            [
                ("@actor", actorUserId), ("@from", from), ("@to", to),
                ("@actorFilter", query.ActorId), ("@entityName", Blank(query.EntityName)), ("@entityId", Blank(query.EntityId)),
                ("@action", Blank(query.Action)), ("@actionPrefix", Blank(query.Action) is { } action && action.EndsWith('.') ? EscapeLike(action) + "%" : null),
                ("@taskId", query.TaskId), ("@departmentId", query.DepartmentId)
            ], cancellationToken);
        return rows.Single();
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static JsonElement? Json(DbDataReader reader, string name)
    {
        var text = reader.GetNullableString(name);
        if (text is null) return null;
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}

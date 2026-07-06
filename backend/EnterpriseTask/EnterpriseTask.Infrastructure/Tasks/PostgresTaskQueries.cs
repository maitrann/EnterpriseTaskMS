using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed class PostgresTaskQueries(ApplicationDbContext dbContext) : PostgresQueryBase(dbContext), ITaskQueries
{
    public async Task<PagedResult<TaskDto>> GetTasksAsync(Guid actorUserId, TaskListQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var offset = (page - 1) * pageSize;
        var countParameters = CreateTaskFilterParameters(actorUserId, taskId: null, query, pageSize: null, offset: null);
        var pageParameters = CreateTaskFilterParameters(actorUserId, taskId: null, query, pageSize, offset);
        var countSql = $"""
            SELECT COUNT(*)::int AS total
            FROM tasks t
            WHERE {TaskVisibilitySql}
              AND {TaskFilterSql};
            """;
        var total = (await QueryAsync(
            countSql,
            reader => reader.GetInt32Value("total"),
            countParameters,
            cancellationToken)).Single();

        var items = await GetTaskRowsAsync(
            pageParameters,
            GetTaskOrderBySql(query.SortBy, query.SortDirection) + " LIMIT @pageSize::int OFFSET @offset::int",
            includeFilters: true,
            cancellationToken);

        return new PagedResult<TaskDto>(items, page, pageSize, total);
    }

    public async Task<TaskDto?> GetTaskAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
    {
        var tasks = await GetTaskRowsAsync(
            CreateTaskFilterParameters(actorUserId, taskId, query: null, pageSize: null, offset: null),
            "ORDER BY t.created_at DESC, t.id DESC",
            includeFilters: false,
            cancellationToken);
        return tasks.SingleOrDefault();
    }

    private async Task<IReadOnlyList<TaskDto>> GetTaskRowsAsync(
        IReadOnlyList<(string Name, object? Value)> parameters,
        string orderAndPageSql,
        bool includeFilters,
        CancellationToken cancellationToken)
    {
        var filterSql = includeFilters ? $" AND {TaskFilterSql}" : string.Empty;
        var tasksSql = $"""
            SELECT
              t.id, t.code, t.project_id, t.parent_task_id, t.title, t.description, t.task_type,
              t.department_id, t.status_id, t.priority_id, t.urgency_level, t.security_level,
              t.reporter_id, t.start_date, t.due_date, t.progress, t.source,
              t.subtask_progress_auto_sync, t.parent_completion_suggested, t.estimated_hours,
              t.actual_hours, t.created_at, t.updated_at,
              (SELECT user_id FROM task_assignments WHERE task_id = t.id AND assignment_type = 'assignee' ORDER BY assigned_at LIMIT 1) AS assignee_id,
              COALESCE((SELECT array_agg(user_id ORDER BY user_id) FROM task_assignments WHERE task_id = t.id AND assignment_type = 'co_assignee'), ARRAY[]::uuid[]) AS collaborator_ids,
              COALESCE((SELECT array_agg(user_id ORDER BY user_id) FROM task_assignments WHERE task_id = t.id AND assignment_type = 'watcher'), ARRAY[]::uuid[]) AS watcher_ids,
              COALESCE((SELECT array_agg(file_name ORDER BY id) FROM attachments WHERE task_id = t.id), ARRAY[]::text[]) AS attachment_names,
              COALESCE((SELECT array_agg(tags.name ORDER BY tags.name) FROM task_tags JOIN tags ON tags.id = task_tags.tag_id WHERE task_tags.task_id = t.id), ARRAY[]::text[]) AS tags,
              COALESCE((SELECT array_agg(content ORDER BY created_at DESC) FROM task_comments WHERE task_id = t.id), ARRAY[]::text[]) AS processing_notes
            FROM tasks t
            WHERE {TaskVisibilitySql}
            {filterSql}
            {orderAndPageSql};
            """;

        var tasks = (await QueryAsync(tasksSql, reader => new TaskDto(
            reader.GetGuidValue("id"),
            reader.GetStringValue("code"),
            reader.GetNullableGuid("project_id"),
            reader.GetNullableGuid("parent_task_id"),
            reader.GetStringValue("title"),
            reader.GetNullableString("description"),
            reader.GetNullableString("task_type"),
            reader.GetNullableInt64("department_id"),
            reader.GetNullableInt64("status_id"),
            reader.GetNullableInt64("priority_id"),
            reader.GetNullableString("urgency_level"),
            reader.GetNullableString("security_level"),
            reader.GetNullableGuid("reporter_id"),
            reader.GetNullableGuid("assignee_id"),
            (Guid[])reader["collaborator_ids"],
            (Guid[])reader["watcher_ids"],
            reader.GetNullableDateOnly("start_date"),
            reader.GetNullableDateOnly("due_date"),
            reader.GetInt32Value("progress"),
            reader.GetNullableString("source"),
            (string[])reader["attachment_names"],
            (string[])reader["tags"],
            (string[])reader["processing_notes"],
            [],
            [],
            reader.GetBooleanValue("subtask_progress_auto_sync"),
            reader.GetBooleanValue("parent_completion_suggested"),
            reader.GetNullableDecimal("estimated_hours"),
            reader.GetNullableDecimal("actual_hours"),
            reader.GetDateTimeOffsetValue("created_at"),
            reader.GetNullableDateTimeOffset("updated_at")),
            parameters,
            cancellationToken)).ToList();

        var visibleTaskIds = tasks.Select(task => task.Id).ToArray();
        var subtasks = visibleTaskIds.Length == 0
            ? []
            : await GetSubtasksAsync(visibleTaskIds, cancellationToken);
        var extensions = visibleTaskIds.Length == 0
            ? []
            : await GetExtensionRequestsAsync(visibleTaskIds, cancellationToken);

        return tasks
            .Select(task => task with
            {
                Subtasks = subtasks.Where(item => item.TaskId == task.Id).ToArray(),
                ExtensionRequests = extensions.Where(item => item.TaskId == task.Id).Select(item => item.Request).ToArray()
            })
            .ToList();
    }

    private static IReadOnlyList<(string Name, object? Value)> CreateTaskFilterParameters(
        Guid actorUserId,
        Guid? taskId,
        TaskListQuery? query,
        int? pageSize,
        int? offset)
    {
        var search = string.IsNullOrWhiteSpace(query?.Search) ? null : query.Search.Trim();

        var parameters = new List<(string Name, object? Value)>
        {
            ("@actorUserId", actorUserId),
            ("@taskId", taskId)
        };

        if (query is not null)
        {
            parameters.AddRange(
            [
                ("@searchPattern", search is null ? null : $"%{EscapeLikePattern(search)}%"),
                ("@statusId", query.StatusId),
                ("@priorityId", query.PriorityId),
                ("@departmentId", query.DepartmentId),
                ("@assigneeId", query.AssigneeId),
                ("@dueFrom", query.DueFrom),
                ("@dueTo", query.DueTo)
            ]);
        }

        if (pageSize is not null && offset is not null)
        {
            parameters.Add(("@pageSize", pageSize));
            parameters.Add(("@offset", offset));
        }

        return parameters;
    }

    private static string GetTaskOrderBySql(TaskSortBy sortBy, TaskSortDirection direction)
    {
        var descending = direction == TaskSortDirection.Desc;
        return sortBy switch
        {
            TaskSortBy.UpdatedAt => descending
                ? "ORDER BY COALESCE(t.updated_at, t.created_at) DESC, t.id DESC"
                : "ORDER BY COALESCE(t.updated_at, t.created_at) ASC, t.id ASC",
            TaskSortBy.DueDate => descending
                ? "ORDER BY t.due_date DESC NULLS LAST, t.id DESC"
                : "ORDER BY t.due_date ASC NULLS LAST, t.id ASC",
            TaskSortBy.Priority => descending
                ? "ORDER BY t.priority_id DESC NULLS LAST, t.id DESC"
                : "ORDER BY t.priority_id ASC NULLS LAST, t.id ASC",
            TaskSortBy.Progress => descending
                ? "ORDER BY t.progress DESC, t.id DESC"
                : "ORDER BY t.progress ASC, t.id ASC",
            TaskSortBy.Title => descending
                ? "ORDER BY lower(t.title) DESC, t.id DESC"
                : "ORDER BY lower(t.title) ASC, t.id ASC",
            TaskSortBy.CreatedAt when !descending => "ORDER BY t.created_at ASC, t.id ASC",
            _ => "ORDER BY t.created_at DESC, t.id DESC"
        };
    }

    private static string EscapeLikePattern(string value)
    {
        return value
            .Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
    }

    private const string TaskFilterSql = """
        (@searchPattern::text IS NULL OR (
          t.code ILIKE @searchPattern::text ESCAPE '\'
          OR t.title ILIKE @searchPattern::text ESCAPE '\'
          OR t.description ILIKE @searchPattern::text ESCAPE '\'
          OR EXISTS (
            SELECT 1
            FROM task_tags tt
            JOIN tags tag ON tag.id = tt.tag_id
            WHERE tt.task_id = t.id
              AND tag.name ILIKE @searchPattern::text ESCAPE '\'
          )
        ))
        AND (@statusId::bigint IS NULL OR t.status_id = @statusId::bigint)
        AND (@priorityId::bigint IS NULL OR t.priority_id = @priorityId::bigint)
        AND (@departmentId::bigint IS NULL OR t.department_id = @departmentId::bigint)
        AND (@assigneeId::uuid IS NULL OR EXISTS (
          SELECT 1
          FROM task_assignments assignee_filter
          WHERE assignee_filter.task_id = t.id
            AND assignee_filter.assignment_type = 'assignee'
            AND assignee_filter.user_id = @assigneeId::uuid
        ))
        AND (@dueFrom::date IS NULL OR (t.due_date IS NOT NULL AND t.due_date >= @dueFrom::date))
        AND (@dueTo::date IS NULL OR (t.due_date IS NOT NULL AND t.due_date <= @dueTo::date))
        """;

    private const string TaskVisibilitySql = """
        (@taskId::uuid IS NULL OR t.id = @taskId::uuid)
        AND t.archived_at IS NULL
        AND (
          EXISTS (
            SELECT 1
            FROM user_roles ur
            JOIN roles r ON r.id = ur.role_id
            WHERE ur.user_id = @actorUserId::uuid
              AND r.code IN ('admin', 'director')
          )
          OR (
            (
              t.created_by = @actorUserId::uuid
              OR t.reporter_id = @actorUserId::uuid
              OR EXISTS (
                SELECT 1
                FROM task_assignments ta
                WHERE ta.task_id = t.id
                  AND ta.user_id = @actorUserId::uuid
              )
              OR (
                t.department_id IS NOT NULL
                AND EXISTS (
                  SELECT 1
                  FROM user_roles ur
                  JOIN roles r ON r.id = ur.role_id
                  WHERE ur.user_id = @actorUserId::uuid
                    AND r.code = 'manager'
                )
                AND (
                  EXISTS (
                    SELECT 1
                    FROM profiles me
                    WHERE me.id = @actorUserId::uuid
                      AND me.department_id = t.department_id
                  )
                  OR EXISTS (
                    SELECT 1
                    FROM user_department_scopes uds
                    WHERE uds.user_id = @actorUserId::uuid
                      AND uds.department_id = t.department_id
                  )
                )
              )
            )
            AND (
              t.is_confidential = FALSE
              OR t.created_by = @actorUserId::uuid
              OR t.reporter_id = @actorUserId::uuid
              OR EXISTS (
                SELECT 1
                FROM task_assignments ta
                WHERE ta.task_id = t.id
                  AND ta.user_id = @actorUserId::uuid
              )
            )
          )
        )
        """;

    public Task<IReadOnlyList<TaskActivityDto>> GetActivitiesAsync(Guid actorUserId, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT a.id, a.task_id, a.user_id, a.action_type, a.old_value, a.new_value, a.created_at
            FROM task_activities a
            WHERE EXISTS (
              SELECT 1
              FROM tasks t
              WHERE t.id = a.task_id
                AND t.archived_at IS NULL
                AND (
                  EXISTS (
                    SELECT 1
                    FROM user_roles ur
                    JOIN roles r ON r.id = ur.role_id
                    WHERE ur.user_id = @actorUserId
                      AND r.code IN ('admin', 'director')
                  )
                  OR (
                    (
                      t.created_by = @actorUserId
                      OR t.reporter_id = @actorUserId
                      OR EXISTS (
                        SELECT 1 FROM task_assignments ta
                        WHERE ta.task_id = t.id AND ta.user_id = @actorUserId
                      )
                      OR (
                        t.department_id IS NOT NULL
                        AND EXISTS (
                          SELECT 1
                          FROM user_roles ur
                          JOIN roles r ON r.id = ur.role_id
                          WHERE ur.user_id = @actorUserId
                            AND r.code = 'manager'
                        )
                        AND (
                          EXISTS (SELECT 1 FROM profiles me WHERE me.id = @actorUserId AND me.department_id = t.department_id)
                          OR EXISTS (SELECT 1 FROM user_department_scopes uds WHERE uds.user_id = @actorUserId AND uds.department_id = t.department_id)
                        )
                      )
                    )
                    AND (
                      t.is_confidential = FALSE
                      OR t.created_by = @actorUserId
                      OR t.reporter_id = @actorUserId
                      OR EXISTS (SELECT 1 FROM task_assignments ta WHERE ta.task_id = t.id AND ta.user_id = @actorUserId)
                    )
                  )
                )
            )
            ORDER BY a.created_at DESC, a.id DESC;
            """;

        return QueryAsync(sql, reader => new TaskActivityDto(
            reader.GetGuidValue("id"),
            reader.GetGuidValue("task_id"),
            reader.GetNullableGuid("user_id"),
            reader.GetNullableString("action_type"),
            reader.GetNullableString("old_value"),
            reader.GetNullableString("new_value"),
            reader.GetDateTimeOffsetValue("created_at")),
            [("@actorUserId", actorUserId)],
            cancellationToken);
    }

    public async Task<TaskFormOptionsDto> GetFormOptionsAsync(Guid actorUserId, CancellationToken cancellationToken)
    {
        var departments = await QueryAsync(
            """
            SELECT d.id, d.name
            FROM departments d
            WHERE
              d.is_active = TRUE
              AND (
              EXISTS (
                SELECT 1
                FROM user_roles ur
                JOIN roles r ON r.id = ur.role_id
                WHERE ur.user_id = @actorUserId
                  AND r.code IN ('admin', 'director')
              )
              OR EXISTS (
                SELECT 1
                FROM profiles me
                WHERE me.id = @actorUserId
                  AND me.department_id = d.id
              )
              OR EXISTS (
                SELECT 1
                FROM user_department_scopes uds
                WHERE uds.user_id = @actorUserId
                  AND uds.department_id = d.id
              )
              )
            ORDER BY d.name;
            """,
            reader => new TaskDepartmentOptionDto(reader.GetInt64Value("id"), reader.GetStringValue("name")),
            [("@actorUserId", actorUserId)],
            cancellationToken);

        var users = await QueryAsync(
            """
            SELECT p.id, COALESCE(p.full_name, p.email, p.employee_code, p.id::text) AS label,
                   COALESCE(p.job_title, '') AS role, p.department_id,
                   COALESCE(array_remove(array_agg(DISTINCT uds.department_id ORDER BY uds.department_id), NULL), ARRAY[]::bigint[]) AS scoped_department_ids
            FROM profiles p
            LEFT JOIN user_department_scopes uds ON uds.user_id = p.id
            WHERE is_active = TRUE
              AND (
                p.id = @actorUserId
                OR EXISTS (
                  SELECT 1
                  FROM user_roles ur
                  JOIN role_permissions rp ON rp.role_id = ur.role_id
                  JOIN permissions perm ON perm.id = rp.permission_id
                  WHERE ur.user_id = @actorUserId
                    AND perm.code = 'task.assign'
                )
              )
            GROUP BY p.id, p.full_name, p.email, p.employee_code, p.job_title, p.department_id
            ORDER BY label;
            """,
            reader => new TaskMemberOptionDto(
                reader.GetGuidValue("id"),
                reader.GetStringValue("label"),
                reader.GetStringValue("role"),
                reader.GetNullableInt64("department_id"),
                (long[])reader["scoped_department_ids"]),
            [("@actorUserId", actorUserId)],
            cancellationToken);

        var priorities = await QueryAsync(
            "SELECT id, name, code::text AS code FROM task_priorities ORDER BY level;",
            reader => new OptionDto<long>(reader.GetInt64Value("id"), reader.GetStringValue("name"), reader.GetStringValue("code")),
            cancellationToken);

        return new TaskFormOptionsDto(
            [
                new("operations", "Vận hành"),
                new("approval", "Phê duyệt"),
                new("support", "Hỗ trợ"),
                new("reporting", "Báo cáo")
            ],
            departments,
            users,
            priorities,
            [
                new("low", "Thấp"),
                new("medium", "Trung bình"),
                new("high", "Cao"),
                new("critical", "Khẩn cấp")
            ],
            [
                new("internal", "Nội bộ"),
                new("confidential", "Bảo mật"),
                new("restricted", "Hạn chế")
            ],
            [
                new("manual", "Tạo thủ công"),
                new("project", "Từ dự án"),
                new("inter-request", "Từ yêu cầu liên phòng ban")
            ]);
    }

    private Task<IReadOnlyList<SubTaskDto>> GetSubtasksAsync(Guid[] taskIds, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT s.id, s.task_id, s.title, s.assignee_id, s.status::text AS status, s.due_date, s.progress, s.done, s.sort_order, s.created_at, s.updated_at, s.completed_at
            FROM subtasks s
            WHERE s.task_id = ANY(@taskIds)
            ORDER BY s.task_id, s.sort_order, s.id;
            """;

        return QueryAsync(sql, reader => new SubTaskDto(
            reader.GetGuidValue("id"),
            reader.GetGuidValue("task_id"),
            reader.GetStringValue("title"),
            reader.GetNullableGuid("assignee_id"),
            reader.GetStringValue("status"),
            reader.GetNullableDateOnly("due_date"),
            reader.GetInt32Value("progress"),
            reader.GetBooleanValue("done"),
            reader.GetDateTimeOffsetValue("created_at").ToUnixTimeMilliseconds(),
            reader.GetNullableDateTimeOffset("updated_at")?.ToUnixTimeMilliseconds(),
            reader.GetNullableDateTimeOffset("completed_at")?.ToUnixTimeMilliseconds(),
            reader.GetInt32Value("sort_order")),
            [("@taskIds", taskIds)],
            cancellationToken);
    }

    private async Task<IReadOnlyList<(Guid TaskId, TaskExtensionRequestDto Request)>> GetExtensionRequestsAsync(Guid[] taskIds, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT e.id, e.task_id, e.requested_due_date, e.reason, e.status::text AS status, e.requested_by_user_id,
                   e.requested_at, e.reviewed_by_user_id, e.reviewed_at, e.review_note
            FROM task_extension_requests e
            WHERE e.task_id = ANY(@taskIds)
            ORDER BY e.requested_at DESC, e.id DESC;
            """;

        return await QueryAsync(sql, reader => (
            reader.GetGuidValue("task_id"),
            new TaskExtensionRequestDto(
                reader.GetGuidValue("id"),
                reader.GetNullableDateOnly("requested_due_date") ?? DateOnly.FromDateTime(DateTime.UtcNow),
                reader.GetStringValue("reason"),
                reader.GetStringValue("status"),
                reader.GetNullableGuid("requested_by_user_id"),
                reader.GetDateTimeOffsetValue("requested_at"),
                reader.GetNullableGuid("reviewed_by_user_id"),
                reader.GetNullableDateTimeOffset("reviewed_at"),
                reader.GetNullableString("review_note"))),
            [("@taskIds", taskIds)],
            cancellationToken);
    }
}

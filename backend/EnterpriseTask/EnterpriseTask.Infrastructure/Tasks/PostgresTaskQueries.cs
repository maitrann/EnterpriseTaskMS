using System.Data;
using Microsoft.EntityFrameworkCore;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskQueries(ApplicationDbContext dbContext) : PostgresQueryBase(dbContext), ITaskQueries
{
    // Shared verbatim by page/count/detail and dashboard aggregates: scope is never applied after LIMIT.
    internal const string ScopeSql = """
        t.archived_at IS NULL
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
                    SELECT 1
                    FROM task_assignments ta
                    WHERE ta.task_id = t.id
                      AND ta.user_id = @actorUserId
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
                      EXISTS (
                        SELECT 1
                        FROM profiles me
                        WHERE me.id = @actorUserId
                          AND me.department_id = t.department_id
                      )
                      OR EXISTS (
                        SELECT 1
                        FROM user_department_scopes uds
                        WHERE uds.user_id = @actorUserId
                          AND uds.department_id = t.department_id
                      )
                    )
                  )
                )
                AND (
                  t.is_confidential = FALSE
                  OR t.created_by = @actorUserId
                  OR t.reporter_id = @actorUserId
                  OR EXISTS (
                    SELECT 1
                    FROM task_assignments ta
                    WHERE ta.task_id = t.id
                      AND ta.user_id = @actorUserId
                  )
                )
              )
              )
        """;
    private static string HasPermissionSql(string code) => $"""
        EXISTS (SELECT 1 FROM user_roles ur JOIN role_permissions rp ON rp.role_id = ur.role_id
                JOIN permissions perm ON perm.id = rp.permission_id
                WHERE ur.user_id = @actorUserId AND perm.code = '{code}')
        """;
    // Editing the whole form needs the task's department, or a part in the work: see PostgresTaskCommands.CanKeepDepartmentAsync.
    private const string UsableDepartmentSql = """
        (t.department_id IS NULL
          OR EXISTS (SELECT 1 FROM user_roles ur JOIN roles r ON r.id = ur.role_id WHERE ur.user_id = @actorUserId AND r.code IN ('admin', 'director'))
          OR EXISTS (SELECT 1 FROM profiles me WHERE me.id = @actorUserId AND me.department_id = t.department_id)
          OR EXISTS (SELECT 1 FROM user_department_scopes uds WHERE uds.user_id = @actorUserId AND uds.department_id = t.department_id)
          OR EXISTS (SELECT 1 FROM task_assignments mine WHERE mine.task_id = t.id AND mine.user_id = @actorUserId AND mine.assignment_type IN ('assignee', 'co_assignee')))
        """;
    private const string FilterSql = $"""
        (@search::text IS NULL OR translate(lower(t.title), 'ÁÀẢÃẠĂẮẰẲẴẶÂẤẦẨẪẬĐÉÈẺẼẸÊẾỀỂỄỆÍÌỈĨỊÓÒỎÕỌÔỐỒỔỖỘƠỚỜỞỠỢÚÙỦŨỤƯỨỪỬỮỰÝỲỶỸỴ', 'áàảãạăắằẳẵặâấầẩẫậđéèẻẽẹêếềểễệíìỉĩịóòỏõọôốồổỗộơớờởỡợúùủũụưứừửữựýỳỷỹỵ') LIKE @search ESCAPE '\' OR translate(lower(t.code), 'ÁÀẢÃẠĂẮẰẲẴẶÂẤẦẨẪẬĐÉÈẺẼẸÊẾỀỂỄỆÍÌỈĨỊÓÒỎÕỌÔỐỒỔỖỘƠỚỜỞỠỢÚÙỦŨỤƯỨỪỬỮỰÝỲỶỸỴ', 'áàảãạăắằẳẵặâấầẩẫậđéèẻẽẹêếềểễệíìỉĩịóòỏõọôốồổỗộơớờởỡợúùủũụưứừửữựýỳỷỹỵ') LIKE @search ESCAPE '\' OR translate(lower(t.description), 'ÁÀẢÃẠĂẮẰẲẴẶÂẤẦẨẪẬĐÉÈẺẼẸÊẾỀỂỄỆÍÌỈĨỊÓÒỎÕỌÔỐỒỔỖỘƠỚỜỞỠỢÚÙỦŨỤƯỨỪỬỮỰÝỲỶỸỴ', 'áàảãạăắằẳẵặâấầẩẫậđéèẻẽẹêếềểễệíìỉĩịóòỏõọôốồổỗộơớờởỡợúùủũụưứừửữựýỳỷỹỵ') LIKE @search ESCAPE '\')
        AND (@department::bigint IS NULL OR t.department_id=@department)
        AND (@project::uuid IS NULL OR t.project_id=@project)
        AND (@priority::bigint IS NULL OR t.priority_id=@priority)
        AND (cardinality(@statuses::bigint[])=0 OR t.status_id=ANY(@statuses))
        AND (@assignee::uuid IS NULL OR EXISTS(SELECT 1 FROM task_assignments a WHERE a.task_id=t.id AND a.assignment_type='assignee' AND a.user_id=@assignee))
        AND (@tag::text IS NULL OR EXISTS(SELECT 1 FROM task_tags tt JOIN tags tg ON tg.id=tt.tag_id WHERE tt.task_id=t.id AND tg.name=@tag))
        AND (@due::text IS NULL OR EXISTS(SELECT 1 FROM (SELECT 1) one LEFT JOIN task_statuses ts ON ts.id=t.status_id
          WHERE CASE @due WHEN 'overdue' THEN {TaskMetricSql.Overdue} ELSE {TaskMetricSql.DueSoon} END))
        AND (@dueFrom::date IS NULL OR t.due_date>=@dueFrom)
        AND (@dueTo::date IS NULL OR t.due_date<=@dueTo)
        """;
    private static string OrderBy(TaskListQuery q)
    {
        var column=q.Sort switch { "updatedAt"=>"t.updated_at", "dueDate"=>"t.due_date", "title"=>"t.title", "priority"=>"t.priority_id", "progress"=>"t.progress", _=>"t.created_at" };
        var direction=q.Direction=="asc"?"ASC":"DESC";
        var nulls=q.Sort is "createdAt" or "title" or "progress" ? "" : " NULLS LAST";
        return $"{column} {direction}{nulls}, t.id {direction}";
    }
    private static IReadOnlyList<(string Name,object? Value)> Parameters(Guid actor, Guid? id, TaskListQuery q)
    {
        var search=string.IsNullOrWhiteSpace(q.Search)?null:"%"+q.Search.Trim().ToLowerInvariant().Replace("\\","\\\\").Replace("%","\\%").Replace("_","\\_")+"%";
        return [("@actorUserId",actor),("@taskId",id),("@search",search),("@department",q.DepartmentId),
            ("@project",q.ProjectId),("@priority",q.PriorityId),("@statuses",q.StatusIds),("@assignee",q.AssigneeId),
            ("@tag",string.IsNullOrWhiteSpace(q.Tag)?null:q.Tag.Trim()),("@due",q.Due),("@today",BusinessDate.Today()),("@dueFrom",q.DueFrom),("@dueTo",q.DueTo),("@take",q.PageSize),("@skip",((long)q.Page-1)*q.PageSize)];
    }
    public async Task<ListPage<TaskDto>> GetTaskPageAsync(Guid actorUserId, TaskListQuery query, CancellationToken cancellationToken)
    {
        var validation=new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        if(!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(query,new(query),validation,true))
            throw new ArgumentException("Invalid task list query.",nameof(query));
        await using var snapshot=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,cancellationToken);
        var totals=await QueryAsync($"SELECT count(*) FROM tasks t WHERE {ScopeSql} AND {FilterSql};",r=>r.GetInt64(0),Parameters(actorUserId,null,query),cancellationToken);
        var items=await ReadTasksAsync(actorUserId,null,query,cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return new(items,totals[0],query.Page,query.PageSize);
    }

    public Task<IReadOnlyList<TaskDto>> GetTasksAsync(Guid actorUserId, CancellationToken cancellationToken)
        => ReadTasksAsync(actorUserId, null, new TaskListQuery { PageSize=100 }, cancellationToken);

    public async Task<TaskDto?> GetTaskAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
    {
        // Parent fields and checklist rows must describe the same committed version.
        await using var snapshot=await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,cancellationToken);
        var task=(await ReadTasksAsync(actorUserId,taskId,new TaskListQuery { PageSize=1 },cancellationToken)).SingleOrDefault();
        await snapshot.CommitAsync(cancellationToken);
        return task;
    }

    private static string BuildReadSql(TaskListQuery query)
    {
        return $"""
            SELECT
              t.id, t.code, t.project_id, t.parent_task_id, t.title, t.description, t.task_type,
              t.department_id, t.status_id, t.priority_id, t.urgency_level, t.security_level,
              t.reporter_id, t.start_date, t.due_date, t.progress, t.source,
              t.subtask_progress_auto_sync, t.parent_completion_suggested, t.estimated_hours,
              t.actual_hours, t.created_at, t.updated_at, t.revision,
              {HasPermissionSql(PermissionCodes.TaskUpdate)} AS can_update,
              ({HasPermissionSql(PermissionCodes.TaskUpdate)} AND {UsableDepartmentSql}) AS can_edit,
              ({HasPermissionSql(PermissionCodes.TaskUpdate)} AND (COALESCE(t.created_by = @actorUserId, FALSE) OR COALESCE(t.reporter_id = @actorUserId, FALSE)
                OR {HasPermissionSql(PermissionCodes.TaskAssign)})) AS can_change_deadline,
              (SELECT count(*)::int FROM task_dependencies dep JOIN tasks p ON p.id = dep.depends_on_id WHERE dep.task_id = t.id AND NOT ({FinishedSql("p")})) AS blocked_by_count,
              (SELECT user_id FROM task_assignments WHERE task_id = t.id AND assignment_type = 'assignee' ORDER BY assigned_at LIMIT 1) AS assignee_id,
              COALESCE((SELECT array_agg(user_id ORDER BY user_id) FROM task_assignments WHERE task_id = t.id AND assignment_type = 'co_assignee'), ARRAY[]::uuid[]) AS collaborator_ids,
              COALESCE((SELECT array_agg(user_id ORDER BY user_id) FROM task_assignments WHERE task_id = t.id AND assignment_type = 'watcher'), ARRAY[]::uuid[]) AS watcher_ids,
              COALESCE((SELECT array_agg(file_name ORDER BY id) FROM attachments WHERE task_id = t.id AND coalesce(to_jsonb(attachments)->>'status','legacy') IN ('available','legacy') AND to_jsonb(attachments)->>'deleted_at' IS NULL), ARRAY[]::text[]) AS attachment_names,
              COALESCE((SELECT array_agg(tags.name ORDER BY tags.name) FROM task_tags JOIN tags ON tags.id = task_tags.tag_id WHERE task_tags.task_id = t.id), ARRAY[]::text[]) AS tags,
              COALESCE((SELECT array_agg(content ORDER BY created_at DESC,id DESC) FROM (SELECT c.content,c.created_at,c.id FROM task_comments c WHERE c.task_id = t.id AND c.deleted_at IS NULL AND public.can_read_task_comment_as(@actorUserId,c.id) ORDER BY c.created_at DESC,c.id DESC LIMIT 25) visible_notes), ARRAY[]::text[]) AS processing_notes
            FROM tasks t
            WHERE {ScopeSql} AND (@taskId::uuid IS NULL OR t.id = @taskId) AND {FilterSql}
            ORDER BY {OrderBy(query)} LIMIT @take OFFSET @skip;
            """;
    }

    private async Task<IReadOnlyList<TaskDto>> ReadTasksAsync(Guid actorUserId, Guid? taskId, TaskListQuery query, CancellationToken cancellationToken)
    {
        var tasksSql = BuildReadSql(query);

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
            reader.GetNullableDateTimeOffset("updated_at"), reader.GetInt64Value("revision"),
            reader.GetBooleanValue("can_update"), reader.GetBooleanValue("can_edit"), reader.GetBooleanValue("can_change_deadline"),
            BlockedByCount: reader.GetInt32Value("blocked_by_count")),
            Parameters(actorUserId, taskId, query),
            cancellationToken)).ToList();

        var visibleTaskIds = tasks.Select(task => task.Id).ToArray();
        var subtasks = visibleTaskIds.Length == 0
            ? []
            : await GetSubtasksAsync(visibleTaskIds, cancellationToken);
        var extensions = visibleTaskIds.Length == 0
            ? []
            : await GetExtensionRequestsAsync(visibleTaskIds, cancellationToken);

        var people = visibleTaskIds.Length == 0
            ? []
            : await GetPeopleAsync(visibleTaskIds, cancellationToken);

        return tasks
            .Select(task => task with
            {
                People = people.Where(item => item.TaskId == task.Id).Select(item => item.Person).ToArray(),
                Subtasks = subtasks.Where(item => item.TaskId == task.Id).ToArray(),
                ExtensionRequests = extensions.Where(item => item.TaskId == task.Id).Select(item => item.Request).ToArray()
            })
            .ToList();
    }

    public Task<IReadOnlyList<TaskActivityDto>> GetActivitiesAsync(Guid actorUserId, CancellationToken cancellationToken, Guid? taskId = null)
    {
        const string sql = """
            SELECT a.id, a.task_id, a.user_id, a.action_type, a.old_value, a.new_value, a.created_at, a.comment_id
            FROM task_activities a
            WHERE (a.comment_id IS NULL OR public.can_read_task_comment_as(@actorUserId,a.comment_id)) AND (@taskId::uuid IS NULL OR a.task_id=@taskId) AND EXISTS (
              SELECT 1
              FROM tasks t
              WHERE t.id = a.task_id AND t.archived_at IS NULL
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
            ORDER BY a.created_at DESC, a.id DESC LIMIT 100;
            """;

        return QueryAsync(sql, reader => new TaskActivityDto(
            reader.GetGuidValue("id"),
            reader.GetGuidValue("task_id"),
            reader.GetNullableGuid("user_id"),
            reader.GetNullableString("action_type"),
            reader.GetNullableString("old_value"),
            reader.GetNullableString("new_value"),
            reader.GetDateTimeOffsetValue("created_at"),reader.GetNullableGuid("comment_id")),
            [("@actorUserId", actorUserId), ("@taskId", taskId)],
            cancellationToken);
    }

    public async Task<TaskFormOptionsDto> GetFormOptionsAsync(Guid actorUserId, CancellationToken cancellationToken)
    {
        var departments = await QueryAsync(
            """
            SELECT d.id, d.name
            FROM departments d
            WHERE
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
            ORDER BY d.name;
            """,
            reader => new TaskDepartmentOptionDto(reader.GetInt64Value("id"), reader.GetStringValue("name")),
            [("@actorUserId", actorUserId)],
            cancellationToken);

        var users = await QueryAsync(
            """
            SELECT p.id, COALESCE(p.full_name, p.email, p.employee_code, p.id::text) AS label,
                   COALESCE(p.job_title, '') AS role, p.department_id, d.name AS department_name
            FROM profiles p
            LEFT JOIN departments d ON d.id = p.department_id
            WHERE p.is_active = TRUE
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
            ORDER BY label;
            """,
            reader => new TaskMemberOptionDto(
                reader.GetGuidValue("id"),
                reader.GetStringValue("label"),
                reader.GetStringValue("role"),
                reader.GetNullableInt64("department_id"), reader.GetNullableString("department_name")),
            [("@actorUserId", actorUserId)],
            cancellationToken);

        var priorities = await QueryAsync(
            "SELECT id, name, code::text AS code FROM task_priorities ORDER BY level;",
            reader => new OptionDto<long>(reader.GetInt64Value("id"), reader.GetStringValue("name"), reader.GetStringValue("code")),
            cancellationToken);

        var permissions = (await QueryAsync(
            $"""
            SELECT {HasPermissionSql(PermissionCodes.TaskCreate)} AS can_create, {HasPermissionSql(PermissionCodes.TaskAssign)} AS can_assign,
                   {HasPermissionSql(PermissionCodes.TaskClose)} AS can_close, {HasPermissionSql(PermissionCodes.TaskReopen)} AS can_reopen;
            """,
            reader => new TaskPermissionsDto(reader.GetBooleanValue("can_create"), reader.GetBooleanValue("can_assign"),
                reader.GetBooleanValue("can_close"), reader.GetBooleanValue("can_reopen")),
            [("@actorUserId", actorUserId)],
            cancellationToken)).Single();

        // Only labels in use on work this reader can see.
        var tags = await QueryAsync(
            $"SELECT DISTINCT tg.name FROM tags tg JOIN task_tags tt ON tt.tag_id = tg.id JOIN tasks t ON t.id = tt.task_id WHERE {ScopeSql} ORDER BY tg.name LIMIT 200;",
            reader => reader.GetStringValue("name"), [("@actorUserId", actorUserId)], cancellationToken);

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
            ],
            permissions,
            tags);
    }

    private Task<IReadOnlyList<(Guid TaskId, TaskMemberOptionDto Person)>> GetPeopleAsync(Guid[] taskIds, CancellationToken cancellationToken)
        => QueryAsync(
            """
            SELECT x.task_id, p.id, COALESCE(p.full_name, p.email, p.employee_code, p.id::text) AS label,
                   COALESCE(p.job_title, '') AS role, p.department_id, d.name AS department_name
            FROM (SELECT task_id, user_id FROM task_assignments WHERE task_id = ANY(@taskIds)
                  UNION SELECT task_id, assignee_id FROM subtasks WHERE task_id = ANY(@taskIds)) x
            JOIN profiles p ON p.id = x.user_id
            LEFT JOIN departments d ON d.id = p.department_id
            ORDER BY label;
            """,
            reader => (reader.GetGuidValue("task_id"), new TaskMemberOptionDto(reader.GetGuidValue("id"),
                reader.GetStringValue("label"), reader.GetStringValue("role"), reader.GetNullableInt64("department_id"), reader.GetNullableString("department_name"))),
            [("@taskIds", taskIds)],
            cancellationToken);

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

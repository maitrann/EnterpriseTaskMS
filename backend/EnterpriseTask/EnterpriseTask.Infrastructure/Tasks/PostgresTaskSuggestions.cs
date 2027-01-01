using System.Data.Common;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Domain.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed class PostgresTaskSuggestions(ApplicationDbContext dbContext, ITaskPolicyQueries policies) : PostgresQueryBase(dbContext), ITaskSuggestions
{
    private const int MaxAtRisk = 5;
    private const int MaxSimilar = 3;
    /// <summary>The latest titles that are compared; older work is rarely meant.</summary>
    private const int MaxCompared = 2000;

    // Every count starts from this set, so a task the reader may not open never changes a number.
    private const string VisibleSql = $"""
        visible AS MATERIALIZED (
          SELECT t.id, t.code, t.title, t.task_type, t.department_id, t.status_id, t.progress, t.start_date, t.due_date, t.created_at, t.completed_at, t.closed_at,
                 {TaskMetricSql.Open} AS is_open, {TaskMetricSql.Overdue} AS is_overdue, {TaskMetricSql.Completed} AS is_done,
                 (SELECT ta.user_id FROM task_assignments ta WHERE ta.task_id = t.id AND ta.assignment_type = 'assignee' ORDER BY ta.assigned_at LIMIT 1) AS assignee_id
          FROM tasks t LEFT JOIN task_statuses ts ON ts.id = t.status_id
          WHERE {PostgresTaskQueries.ScopeSql}
        )
        """;

    // Unfinished predecessors are counted even when hidden, exactly as the task detail already does; only visible ones give their deadline.
    private static readonly string RiskSql = $"""
        WITH {VisibleSql}
        SELECT v.id, v.code, v.title, v.status_id, v.progress, v.due_date, v.is_open, v.assignee_id,
               COALESCE(v.start_date, (v.created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date) AS start_day,
               (SELECT COALESCE(p.full_name, p.email) FROM profiles p WHERE p.id = v.assignee_id) AS assignee_name,
               (SELECT count(*) FROM task_dependencies d JOIN tasks w ON w.id = d.depends_on_id WHERE d.task_id = v.id AND NOT ({PostgresTaskQueries.FinishedSql("w")})) AS waiting_for,
               (SELECT count(*) FROM task_dependencies d JOIN visible w ON w.id = d.depends_on_id WHERE d.task_id = v.id AND w.is_open AND w.due_date > v.due_date) AS waiting_later,
               (SELECT count(*) FROM task_extension_requests e WHERE e.task_id = v.id AND e.status = 'approved') AS extensions,
               (SELECT count(*) FROM visible o WHERE o.assignee_id = v.assignee_id AND o.id <> v.id AND o.is_open AND o.due_date <= v.due_date) AS assignee_load
        FROM visible v
        """;

    public async Task<TaskRiskDto?> GetRiskAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
    {
        var today = BusinessDate.Today();
        var row = (await QueryAsync(RiskSql + " WHERE v.id = @taskId;",
            reader => (Open: reader.GetBooleanValue("is_open"), Facts: ReadFacts(reader, today)),
            [("@actorUserId", actorUserId), ("@today", today), ("@taskId", taskId)], cancellationToken)).SingleOrDefault();
        if (row.Facts is null) return null;
        if (!row.Open) return new("finished", []);
        var risk = TaskRiskPolicy.Evaluate(row.Facts);
        return new(Name(risk.Level), risk.Reasons);
    }

    public async Task<IReadOnlyList<TaskAtRiskDto>> GetAtRiskAsync(Guid actorUserId, CancellationToken cancellationToken)
    {
        var today = BusinessDate.Today();
        // Late work has its own list on the dashboard. The nearest deadlines are enough to fill a short one.
        var rows = await QueryAsync(RiskSql + " WHERE v.is_open AND NOT v.is_overdue AND v.due_date IS NOT NULL ORDER BY v.due_date, v.code LIMIT 300;",
            reader => (Id: reader.GetGuidValue("id"), Code: reader.GetStringValue("code"), Title: reader.GetStringValue("title"),
                Assignee: reader.GetNullableString("assignee_name"), Facts: ReadFacts(reader, today)),
            [("@actorUserId", actorUserId), ("@today", today)], cancellationToken);
        return rows.Select(row => (Row: row, Risk: TaskRiskPolicy.Evaluate(row.Facts)))
            .Where(item => item.Risk.Level >= TaskRiskLevel.Medium)
            .OrderByDescending(item => item.Risk.Level) // stable: the nearest deadline stays first
            .Take(MaxAtRisk)
            .Select(item => new TaskAtRiskDto(item.Row.Id, item.Row.Code, item.Row.Title, item.Row.Facts.DueDate!.Value, item.Row.Facts.Progress,
                item.Row.Assignee, Name(item.Risk.Level), item.Risk.Reasons))
            .ToArray();
    }

    public async Task<IReadOnlyList<SimilarTaskDto>> FindSimilarAsync(Guid actorUserId, SimilarTaskQuery query, CancellationToken cancellationToken)
    {
        var duplicates = query.Mode == "duplicate";
        var tasks = await QueryAsync($"""
            SELECT t.id, t.code, t.title, t.status_id, t.due_date,
                   (SELECT COALESCE(p.full_name, p.email) FROM task_assignments ta JOIN profiles p ON p.id = ta.user_id
                    WHERE ta.task_id = t.id AND ta.assignment_type = 'assignee' ORDER BY ta.assigned_at LIMIT 1) AS assignee_name
            FROM tasks t LEFT JOIN task_statuses ts ON ts.id = t.status_id
            WHERE {PostgresTaskQueries.ScopeSql} {(duplicates ? $"AND {TaskMetricSql.Open}" : "")}
            ORDER BY t.created_at DESC, t.id LIMIT {MaxCompared};
            """,
            reader => new SimilarTaskDto(reader.GetGuidValue("id"), reader.GetStringValue("code"), reader.GetStringValue("title"), reader.GetNullableInt64("status_id"),
                reader.GetNullableDateOnly("due_date"), reader.GetNullableString("assignee_name")),
            [("@actorUserId", actorUserId)], cancellationToken);
        var ranked = duplicates
            ? tasks.Select(task => (Task: task, Rank: -TitleMatchPolicy.Likeness(query.Text, task.Title))).Where(item => -item.Rank >= TitleMatchPolicy.DuplicateFrom)
            : tasks.Select(task => (Task: task, Cost: TitleMatchPolicy.TypingCost(query.Text, $"{task.Code} {task.Title}"))).Where(item => item.Cost is not null).Select(item => (item.Task, Rank: (double)item.Cost!.Value));
        return ranked.OrderBy(item => item.Rank).Take(MaxSimilar).Select(item => item.Task).ToArray();
    }

    public async Task<TaskSuggestionsDto?> SuggestAsync(Guid actorUserId, TaskSuggestionQuery query, CancellationToken cancellationToken)
    {
        var today = BusinessDate.Today();
        var waiting = 0;
        if (query.TaskId is { } taskId)
        {
            var found = await QueryAsync($"""
                WITH {VisibleSql}
                SELECT (SELECT count(*) FROM task_dependencies d JOIN visible w ON w.id = d.task_id WHERE d.depends_on_id = v.id AND w.is_open) AS waiting
                FROM visible v WHERE v.id = @taskId;
                """, reader => reader.GetInt32Value("waiting"), [("@actorUserId", actorUserId), ("@today", today), ("@taskId", taskId)], cancellationToken);
            if (found.Count == 0) return null;
            waiting = found[0];
        }

        var canSuggestPeople = query.DepartmentId is not null
            && await policies.HasPermissionAsync(actorUserId, PermissionCodes.TaskAssign, cancellationToken)
            && await policies.CanUseDepartmentAsync(actorUserId, query.DepartmentId, cancellationToken);
        return new(
            canSuggestPeople ? AssigneeSuggestionPolicy.Rank(await GetPeopleAsync(actorUserId, query, today, cancellationToken)) : null,
            PrioritySuggestionPolicy.Suggest(today, query.DueDate, query.UrgencyLevel, waiting));
    }

    /// <summary>The staff of the department, and people of other departments who work or recently worked for it.</summary>
    private Task<IReadOnlyList<AssigneeFacts>> GetPeopleAsync(Guid actorUserId, TaskSuggestionQuery query, DateOnly today, CancellationToken cancellationToken)
        => QueryAsync($"""
            WITH {VisibleSql}, work AS (
              SELECT v.*, (COALESCE(v.completed_at, v.closed_at) AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS done_day
              FROM visible v WHERE v.assignee_id IS NOT NULL AND (@taskId::uuid IS NULL OR v.id <> @taskId)
            )
            SELECT p.id, COALESCE(p.full_name, p.email, p.employee_code, p.id::text) AS name,
                   count(*) FILTER (WHERE w.is_open) AS open_tasks,
                   count(*) FILTER (WHERE w.is_overdue) AS overdue_tasks,
                   count(*) FILTER (WHERE w.is_open AND NOT w.is_overdue AND w.due_date BETWEEN @dueDate::date - 3 AND @dueDate::date + 3) AS due_around,
                   count(*) FILTER (WHERE w.is_done AND w.done_day >= @today - 180 AND w.task_type = @taskType::text) AS same_type,
                   count(*) FILTER (WHERE w.is_done AND w.done_day >= @today - 180 AND w.due_date IS NOT NULL) AS judged,
                   count(*) FILTER (WHERE w.is_done AND w.done_day >= @today - 180 AND w.done_day <= w.due_date) AS on_time
            FROM profiles p LEFT JOIN work w ON w.assignee_id = p.id
            WHERE p.is_active AND (p.department_id = @department OR p.id IN (SELECT x.assignee_id FROM work x WHERE x.department_id = @department AND (x.is_open OR x.done_day >= @today - 180)))
              AND (@exclude::uuid IS NULL OR p.id <> @exclude)
            GROUP BY p.id;
            """,
            reader => new AssigneeFacts(reader.GetGuidValue("id"), reader.GetStringValue("name"), reader.GetInt32Value("open_tasks"), reader.GetInt32Value("overdue_tasks"),
                reader.GetInt32Value("due_around"), reader.GetInt32Value("same_type"), reader.GetInt32Value("judged"), reader.GetInt32Value("on_time")),
            [("@actorUserId", actorUserId), ("@today", today), ("@taskId", query.TaskId), ("@department", query.DepartmentId), ("@exclude", query.ExcludeUserId),
                ("@dueDate", query.DueDate), ("@taskType", string.IsNullOrWhiteSpace(query.TaskType) ? null : query.TaskType.Trim())], cancellationToken);

    private static TaskRiskFacts ReadFacts(DbDataReader reader, DateOnly today) => new(
        today, reader.GetNullableDateOnly("start_day")!.Value, reader.GetNullableDateOnly("due_date"), reader.GetNullableInt64("status_id"),
        reader.GetInt32Value("progress"), reader.GetNullableGuid("assignee_id") is not null, reader.GetInt32Value("waiting_for"),
        reader.GetInt32Value("waiting_later"), reader.GetInt32Value("extensions"), reader.GetInt32Value("assignee_load"));

    private static string Name(TaskRiskLevel level) => level.ToString().ToLowerInvariant();
}

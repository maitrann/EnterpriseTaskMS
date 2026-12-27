using System.Data;
using System.Data.Common;
using EnterpriseTask.Application.Reports;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseTask.Infrastructure.Reports;

public sealed class PostgresTaskReportQueries(ApplicationDbContext dbContext) : PostgresQueryBase(dbContext), ITaskReportQueries
{
    internal const int MaxRows = 5000;

    // Every figure and every exported row starts from the tasks this reader may open.
    private const string WorkSql = $"""
        WITH work AS (
          SELECT t.id, t.code, t.title, t.department_id, t.due_date, t.progress, t.priority_id, ts.name AS status,
                 (t.created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS created_day,
                 CASE WHEN {TaskMetricSql.Completed} THEN (COALESCE(t.completed_at, t.closed_at) AT TIME ZONE 'Asia/Ho_Chi_Minh')::date END AS done_day,
                 {TaskMetricSql.Open} AS is_open, {TaskMetricSql.Overdue} AS is_overdue,
                 (SELECT a.user_id FROM task_assignments a WHERE a.task_id = t.id AND a.assignment_type = 'assignee' ORDER BY a.assigned_at LIMIT 1) AS assignee_id
          FROM tasks t LEFT JOIN task_statuses ts ON ts.id = t.status_id
          WHERE {PostgresTaskQueries.ScopeSql} AND (@department::bigint IS NULL OR t.department_id = @department)
        )
        """;
    private const string CreatedNow = "w.created_day BETWEEN @from AND @to";
    private const string DoneNow = "COALESCE(w.done_day BETWEEN @from AND @to, FALSE)";
    private const string FiguresSql = $"""
        (count(w.id) FILTER (WHERE {CreatedNow}))::int AS created,
        (count(w.id) FILTER (WHERE {DoneNow}))::int AS completed,
        (count(w.id) FILTER (WHERE {DoneNow} AND w.done_day <= w.due_date))::int AS on_time,
        (count(w.id) FILTER (WHERE {DoneNow} AND w.done_day > w.due_date))::int AS late,
        (count(w.id) FILTER (WHERE {DoneNow} AND w.due_date IS NULL))::int AS no_deadline,
        (count(w.id) FILTER (WHERE w.is_open))::int AS open,
        (count(w.id) FILTER (WHERE w.is_overdue))::int AS overdue
        """;
    private const string AnythingToShow = $"HAVING bool_or({CreatedNow} OR {DoneNow} OR w.is_open)";

    public async Task<TaskReportDto> GetAsync(Guid actorUserId, TaskReportQuery query, DateOnly today, CancellationToken cancellationToken)
    {
        // The parts are shown together, so they must describe the same committed state.
        await using var snapshot = await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var report = await ReadAsync(Parameters(actorUserId, query, today), query, today, cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return report;
    }

    public async Task<byte[]> ExportAsync(Guid actorUserId, TaskReportQuery query, DateOnly today, CancellationToken cancellationToken)
    {
        await using var snapshot = await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var parameters = Parameters(actorUserId, query, today);
        var report = await ReadAsync(parameters, query, today, cancellationToken);
        var rows = await QueryAsync(
            $"""
            {WorkSql}
            SELECT w.code, w.title, d.name AS department, COALESCE(p.full_name, p.email) AS assignee, w.status, pr.name AS priority,
                   w.created_day, w.due_date, w.done_day, w.progress
            FROM work w LEFT JOIN departments d ON d.id = w.department_id LEFT JOIN profiles p ON p.id = w.assignee_id
              LEFT JOIN task_priorities pr ON pr.id = w.priority_id
            WHERE {CreatedNow} OR {DoneNow}
            ORDER BY w.created_day DESC, w.code DESC LIMIT {MaxRows + 1};
            """,
            reader => new TaskReportRow(
                reader.GetStringValue("code"), reader.GetStringValue("title"), reader.GetNullableString("department"), reader.GetNullableString("assignee"),
                reader.GetNullableString("status"), reader.GetNullableString("priority"), reader.GetNullableDateOnly("created_day")!.Value,
                reader.GetNullableDateOnly("due_date"), reader.GetNullableDateOnly("done_day"), reader.GetInt32Value("progress")),
            parameters, cancellationToken);
        var department = query.DepartmentId is null ? null : (await QueryAsync("SELECT name FROM departments WHERE id = @department;",
            reader => reader.GetStringValue("name"), [("@department", query.DepartmentId)], cancellationToken)).FirstOrDefault();
        await snapshot.CommitAsync(cancellationToken);
        return TaskReportWorkbook.Create(report, rows, department, MaxRows);
    }

    private async Task<TaskReportDto> ReadAsync(
        IReadOnlyList<(string Name, object? Value)> parameters, TaskReportQuery query, DateOnly today, CancellationToken cancellationToken)
    {
        var (from, to) = (query.From!.Value, query.To!.Value);
        var totals = (await QueryAsync($"{WorkSql} SELECT {FiguresSql} FROM work w;", Figures, parameters, cancellationToken))[0];
        var days = await QueryAsync(
            $"""
            {WorkSql}
            SELECT day, sum(created)::int AS created, sum(completed)::int AS completed
            FROM (SELECT created_day AS day, 1 AS created, 0 AS completed FROM work UNION ALL SELECT done_day, 0, 1 FROM work) e
            WHERE day BETWEEN @from AND @to GROUP BY day;
            """,
            reader => (Day: reader.GetNullableDateOnly("day")!.Value, Created: reader.GetInt32Value("created"), Completed: reader.GetInt32Value("completed")),
            parameters, cancellationToken);
        var departments = await QueryAsync(
            $"""
            {WorkSql}
            SELECT d.id::text AS id, COALESCE(d.name, 'Chưa gán phòng ban') AS name, NULL::text AS department_name, {FiguresSql}
            FROM work w LEFT JOIN departments d ON d.id = w.department_id
            GROUP BY d.id, d.name {AnythingToShow} ORDER BY d.name NULLS LAST;
            """, Group, parameters, cancellationToken);
        var people = await QueryAsync(
            $"""
            {WorkSql}
            SELECT p.id::text AS id, COALESCE(p.full_name, p.email, 'Chưa phân công') AS name, d.name AS department_name, {FiguresSql}
            FROM work w LEFT JOIN profiles p ON p.id = w.assignee_id LEFT JOIN departments d ON d.id = p.department_id
            GROUP BY p.id, d.name {AnythingToShow} ORDER BY completed DESC, open DESC, name;
            """, Group, parameters, cancellationToken);

        var trend = ReportPeriods.Split(from, to).Select(period =>
        {
            var inside = days.Where(day => day.Day >= period.Start && day.Day <= period.End).ToArray();
            return new TaskReportPeriod(period.Start, period.End, inside.Sum(day => day.Created), inside.Sum(day => day.Completed));
        }).ToArray();
        return new TaskReportDto(from, to, today, ReportPeriods.IntervalFor(from, to), totals, trend, departments, people);
    }

    private static IReadOnlyList<(string Name, object? Value)> Parameters(Guid actorUserId, TaskReportQuery query, DateOnly today)
        => [("@actorUserId", actorUserId), ("@today", today), ("@from", query.From), ("@to", query.To), ("@department", query.DepartmentId)];

    private static TaskReportFigures Figures(DbDataReader reader) => new(
        reader.GetInt32Value("created"), reader.GetInt32Value("completed"), reader.GetInt32Value("on_time"), reader.GetInt32Value("late"),
        reader.GetInt32Value("no_deadline"), reader.GetInt32Value("open"), reader.GetInt32Value("overdue"));

    private static TaskReportGroup Group(DbDataReader reader)
        => new(reader.GetNullableString("id"), reader.GetStringValue("name"), reader.GetNullableString("department_name"), Figures(reader));
}
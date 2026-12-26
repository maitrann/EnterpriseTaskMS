using System.Data;
using EnterpriseTask.Application.Dashboard;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseTask.Infrastructure.Dashboard;

public sealed class PostgresDashboardQueries(ApplicationDbContext dbContext) : PostgresQueryBase(dbContext), IDashboardQueries
{
    private const int SpotlightSize = 5;

    public async Task<DashboardSummaryDto> GetSummaryAsync(Guid actorUserId, DateOnly today, CancellationToken cancellationToken)
    {
        const string source = $"FROM tasks t LEFT JOIN task_statuses ts ON ts.id = t.status_id WHERE {PostgresTaskQueries.ScopeSql}";
        const string metricsSql = $"""
            SELECT
              count(*)::int AS total,
              (count(*) FILTER (WHERE {TaskMetricSql.Open}))::int AS open,
              (count(*) FILTER (WHERE {TaskMetricSql.Completed}))::int AS completed,
              (count(*) FILTER (WHERE {TaskMetricSql.Cancelled}))::int AS cancelled,
              (count(*) FILTER (WHERE {TaskMetricSql.Overdue}))::int AS overdue,
              (count(*) FILTER (WHERE {TaskMetricSql.DueSoon}))::int AS due_soon
            {source};
            """;
        const string spotlightSql = $"""
            SELECT t.id, t.code, t.title, t.description, t.priority_id, t.progress, t.due_date, {TaskMetricSql.Overdue} AS is_overdue
            {source} AND {TaskMetricSql.Open}
            ORDER BY is_overdue DESC, t.priority_id DESC NULLS LAST, t.due_date NULLS LAST, t.id
            LIMIT @take;
            """;

        // The cards and the list must describe the same committed state.
        await using var snapshot = await DbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var metrics = (await QueryAsync(metricsSql, reader =>
        {
            var open = reader.GetInt32Value("open");
            var overdue = reader.GetInt32Value("overdue");
            var dueSoon = reader.GetInt32Value("due_soon");
            return new DashboardTaskMetricsDto(
                reader.GetInt32Value("total"), open, reader.GetInt32Value("completed"), reader.GetInt32Value("cancelled"),
                overdue, dueSoon, open - overdue - dueSoon);
        }, [("@actorUserId", actorUserId), ("@today", today)], cancellationToken))[0];
        var spotlight = await QueryAsync(spotlightSql, reader => new DashboardSpotlightTaskDto(
            reader.GetGuidValue("id"),
            reader.GetStringValue("code"),
            reader.GetStringValue("title"),
            reader.GetNullableString("description"),
            reader.GetNullableInt64("priority_id"),
            reader.GetInt32Value("progress"),
            reader.GetNullableDateOnly("due_date"),
            reader.GetBooleanValue("is_overdue")),
            [("@actorUserId", actorUserId), ("@today", today), ("@take", SpotlightSize)], cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        return new DashboardSummaryDto(today, metrics, spotlight);
    }
}
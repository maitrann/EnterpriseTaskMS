using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Tasks;

public sealed partial class PostgresTaskQueries
{
    /// <summary>Same rule as guard_task_completion() in migration 0012.</summary>
    internal static string FinishedSql(string alias) => $"{alias}.archived_at IS NOT NULL OR COALESCE({alias}.status_id, 0) IN (5, 6, 8)";

    public async Task<TaskDependenciesDto?> GetDependenciesAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken)
    {
        var task = await GetTaskAsync(actorUserId, taskId, cancellationToken);
        if (task is null) return null;

        // ScopeSql keeps out the tasks this reader may not open; the badge count still includes them.
        Task<IReadOnlyList<TaskDependencyDto>> LinkedAsync(string from, string to) => QueryAsync(
            $"""
            SELECT t.id, t.code, t.title, t.status_id, t.due_date, ({FinishedSql("t")}) AS finished
            FROM task_dependencies d JOIN tasks t ON t.id = d.{to}
            WHERE d.{from} = @taskId AND {ScopeSql}
            ORDER BY finished, t.due_date NULLS LAST, t.code;
            """,
            reader => new TaskDependencyDto(reader.GetGuidValue("id"), reader.GetStringValue("code"), reader.GetStringValue("title"),
                reader.GetNullableInt64("status_id"), reader.GetNullableDateOnly("due_date"), reader.GetBooleanValue("finished")),
            [("@actorUserId", actorUserId), ("@taskId", taskId)], cancellationToken);

        var waitsFor = await LinkedAsync("task_id", "depends_on_id");
        var blocks = await LinkedAsync("depends_on_id", "task_id");
        return new(waitsFor, blocks, Math.Max(0, task.BlockedByCount - waitsFor.Count(item => !item.Finished)), task.CanChangeDeadline);
    }
}
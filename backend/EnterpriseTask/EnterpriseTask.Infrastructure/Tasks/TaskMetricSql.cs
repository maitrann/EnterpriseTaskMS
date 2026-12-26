namespace EnterpriseTask.Infrastructure.Tasks;

/// <summary>
/// One definition of open/completed/overdue for every aggregate. Expects tasks as <c>t</c>,
/// a LEFT JOINed task_statuses as <c>ts</c> and a <c>@today</c> date. Each predicate is never NULL.
/// </summary>
internal static class TaskMetricSql
{
    public const string Open = "(COALESCE(ts.code::text, 'new') NOT IN ('completed', 'closed', 'cancelled'))";
    public const string Completed = "(COALESCE(ts.code::text, 'new') IN ('completed', 'closed'))";
    public const string Cancelled = "(COALESCE(ts.code::text, 'new') = 'cancelled')";
    public const string Overdue = $"({Open} AND (COALESCE(ts.code::text, 'new') = 'overdue' OR COALESCE(t.due_date < @today, FALSE)))";
    public const string DueSoon = $"({Open} AND NOT {Overdue} AND COALESCE(t.due_date <= @today + 2, FALSE))";
    /// <summary>Open tasks that can be judged on time or late.</summary>
    public const string OpenWithDeadline = $"({Open} AND (t.due_date IS NOT NULL OR {Overdue}))";
}
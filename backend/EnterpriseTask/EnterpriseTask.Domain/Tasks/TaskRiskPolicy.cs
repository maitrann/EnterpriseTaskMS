namespace EnterpriseTask.Domain.Tasks;

/// <summary>Why a rule answered as it did. The screen words it from the code and the number.</summary>
public sealed record SuggestionReason(string Code, int? Value = null);

public enum TaskRiskLevel { Unknown, Low, Medium, High }

/// <summary>What is known about an unfinished task on a given day.</summary>
/// <param name="StartDate">Planned start, or the day it was created.</param>
/// <param name="LaterPredecessors">Unfinished predecessors whose own deadline is after this one.</param>
/// <param name="AssigneeLoad">Other open tasks of the assignee due no later than this one.</param>
public sealed record TaskRiskFacts(
    DateOnly Today, DateOnly StartDate, DateOnly? DueDate, long? StatusId, int Progress, bool HasAssignee,
    int UnfinishedPredecessors = 0, int LaterPredecessors = 0, int ApprovedExtensions = 0, int AssigneeLoad = 0);

public sealed record TaskRisk(TaskRiskLevel Level, IReadOnlyList<SuggestionReason> Reasons);

/// <summary>
/// Fixed points per sign that a deadline will be missed. The weights are a judgement, not measured on real history:
/// see docs/progress/P3-10.md before changing them.
/// </summary>
public static class TaskRiskPolicy
{
    public const int SoonDays = 2;
    public const int BehindPercent = 25;
    public const int FarBehindPercent = 50;
    public const int BusyTasks = 5;
    private const int MediumFrom = 2;
    private const int HighFrom = 4;

    public static TaskRisk Evaluate(TaskRiskFacts facts)
    {
        if (facts.DueDate is not { } due)
            return facts.StatusId == TaskStatusIds.Overdue
                ? new(TaskRiskLevel.High, [new("overdue", 0)])
                : new(TaskRiskLevel.Unknown, [new("noDeadline")]);

        var daysLeft = due.DayNumber - facts.Today.DayNumber;
        var signs = new List<(int Points, SuggestionReason Reason)>();
        void Add(bool applies, int points, string code, int? value = null) { if (applies) signs.Add((points, new(code, value))); }

        var overdue = daysLeft < 0 || facts.StatusId == TaskStatusIds.Overdue;
        Add(overdue, HighFrom, "overdue", Math.Max(0, -daysLeft));
        Add(!overdue && daysLeft <= SoonDays, 1, "dueSoon", daysLeft);

        // Work waiting for approval is done by its assignee; its progress says nothing about the deadline.
        var elapsed = ElapsedPercent(facts.StartDate, due, facts.Today);
        var behind = facts.StatusId == TaskStatusIds.PendingReview ? 0 : elapsed - facts.Progress;
        Add(!overdue && behind >= BehindPercent, behind >= FarBehindPercent ? 3 : 2, "behind", elapsed);

        Add(facts.UnfinishedPredecessors > 0, 2, "blocked", facts.UnfinishedPredecessors);
        Add(facts.LaterPredecessors > 0, 1, "blockedPastDeadline", facts.LaterPredecessors);
        Add(!facts.HasAssignee, daysLeft <= 7 ? 2 : 1, "unassigned");
        Add(facts.StatusId == TaskStatusIds.OnHold, 1, "onHold");
        Add(facts.ApprovedExtensions > 0, 1, "extended", facts.ApprovedExtensions);
        Add(facts.AssigneeLoad >= BusyTasks, 1, "busyAssignee", facts.AssigneeLoad);

        var points = signs.Sum(sign => sign.Points);
        var level = points >= HighFrom ? TaskRiskLevel.High : points >= MediumFrom ? TaskRiskLevel.Medium : TaskRiskLevel.Low;
        return new(level, signs.OrderByDescending(sign => sign.Points).Select(sign => sign.Reason).ToArray());
    }

    /// <summary>Share of the planned time already used, 0 to 100.</summary>
    public static int ElapsedPercent(DateOnly start, DateOnly due, DateOnly today)
    {
        if (today <= start) return 0;
        var total = due.DayNumber - start.DayNumber;
        return total <= 0 ? 100 : Math.Clamp((today.DayNumber - start.DayNumber) * 100 / total, 0, 100);
    }
}

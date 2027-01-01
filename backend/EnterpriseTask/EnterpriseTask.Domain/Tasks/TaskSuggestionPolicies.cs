namespace EnterpriseTask.Domain.Tasks;

/// <summary>Counts for one person, taken only from tasks the reader may open.</summary>
/// <param name="DueAround">Open tasks due within three days of the new deadline.</param>
/// <param name="SameTypeDone">Finished tasks of the same type in the last 180 days.</param>
/// <param name="JudgedDone">Finished tasks of the last 180 days that had a deadline.</param>
public sealed record AssigneeFacts(Guid UserId, string Name, int OpenTasks, int OverdueTasks, int DueAround, int SameTypeDone, int JudgedDone, int OnTimeDone);

public sealed record AssigneeSuggestion(Guid UserId, string Name, IReadOnlyList<SuggestionReason> Reasons);

/// <summary>Orders people by free capacity first, then by experience with the work and by finishing on time.</summary>
public static class AssigneeSuggestionPolicy
{
    public const int MaxSuggestions = 3;
    /// <summary>Below this an on-time rate is chance, so it neither counts nor is shown.</summary>
    public const int MinJudged = 3;

    public static IReadOnlyList<AssigneeSuggestion> Rank(IEnumerable<AssigneeFacts> people) => people
        .OrderByDescending(Score).ThenBy(person => person.OpenTasks).ThenBy(person => person.Name, StringComparer.Ordinal).ThenBy(person => person.UserId)
        .Take(MaxSuggestions)
        .Select(person => new AssigneeSuggestion(person.UserId, person.Name, Reasons(person).ToArray()))
        .ToArray();

    private static int Score(AssigneeFacts person) =>
        -6 * Math.Min(person.OpenTasks, 10)
        - 8 * Math.Min(person.OverdueTasks, 4)
        - 5 * Math.Min(person.DueAround, 4)
        + 5 * Math.Min(person.SameTypeDone, 5)
        + (OnTimePercent(person) is { } rate ? (rate - 50) * 3 / 10 : 0);

    private static int? OnTimePercent(AssigneeFacts person)
        => person.JudgedDone >= MinJudged ? person.OnTimeDone * 100 / person.JudgedDone : null;

    private static IEnumerable<SuggestionReason> Reasons(AssigneeFacts person)
    {
        yield return new("openTasks", person.OpenTasks);
        if (person.OverdueTasks > 0) yield return new("overdueTasks", person.OverdueTasks);
        if (person.DueAround > 0) yield return new("dueAround", person.DueAround);
        if (person.SameTypeDone > 0) yield return new("sameTypeDone", person.SameTypeDone);
        if (OnTimePercent(person) is { } rate) yield return new("onTimeRate", rate);
    }
}

/// <param name="PriorityId">1 low, 2 medium, 3 high, 4 critical, as in task_priorities.</param>
public sealed record PrioritySuggestion(long PriorityId, IReadOnlyList<SuggestionReason> Reasons);

public static class PrioritySuggestionPolicy
{
    /// <summary>Null when nothing is known that could justify a priority.</summary>
    public static PrioritySuggestion? Suggest(DateOnly today, DateOnly? dueDate, string? urgencyLevel, int waitingTasks)
    {
        var points = 0;
        var reasons = new List<SuggestionReason>();
        if (dueDate is { } due)
        {
            var days = due.DayNumber - today.DayNumber;
            points += days <= 1 ? 3 : days <= 3 ? 2 : days <= 7 ? 1 : 0;
            reasons.Add(days < 0 ? new("overdue", -days) : new("daysLeft", days));
        }
        var urgency = urgencyLevel switch { "critical" => 3, "high" => 2, "medium" => 1, "low" => 0, _ => (int?)null };
        if (urgency is { } level) { points += level; reasons.Add(new("urgency", level)); }
        if (waitingTasks > 0) { points += waitingTasks >= 3 ? 2 : 1; reasons.Add(new("waitingTasks", waitingTasks)); }
        if (reasons.Count == 0) return null;
        return new(points >= 5 ? 4 : points >= 3 ? 3 : points >= 1 ? 2 : 1, reasons);
    }
}

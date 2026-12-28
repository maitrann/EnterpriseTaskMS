using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace EnterpriseTask.Application.Tasks;

/// <summary>What a template fills in. Security level is left out: everyone in the department can read a template.</summary>
public sealed record TaskTemplateContent(
    [Required, StringLength(250)] string Title,
    [StringLength(10000)] string? Description,
    [StringLength(100)] string? TaskType,
    Guid? ProjectId,
    Guid? AssigneeId,
    [MaxLength(50)] Guid[]? CollaboratorIds,
    [MaxLength(50)] Guid[]? WatcherIds,
    long? PriorityId,
    [StringLength(60)] string? UrgencyLevel,
    [Range(0, 999999)] decimal? EstimatedHours,
    [Range(0, 365)] int? DueInDays,
    [MaxLength(20)] string[]? Tags)
{
    /// <summary>The task to create for one day. A task made late is never born overdue.</summary>
    public CreateTaskRequest ToRequest(long departmentId, DateOnly day, DateOnly today)
    {
        var due = DueInDays is { } days ? day.AddDays(days) : (DateOnly?)null;
        return new(TaskSchedule.FillTitle(Title, day), Description, TaskType, ProjectId, null, departmentId, AssigneeId, PriorityId,
            day, due < today ? today : due, EstimatedHours, null, UrgencyLevel, null, CollaboratorIds, WatcherIds, Tags);
    }
}

public sealed record SaveTaskTemplateRequest(
    [Required, StringLength(100)] string Name,
    [Required, Range(1, long.MaxValue)] long? DepartmentId,
    [Required] TaskTemplateContent Content,
    string? RepeatKind,
    int? RepeatDay) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (RepeatKind is null ? RepeatDay is not null : !TaskSchedule.IsValid(RepeatKind, RepeatDay))
            yield return new("Unsupported schedule.", [nameof(RepeatDay)]);
    }
}

/// <param name="Suggested">Title and dates as they would be for a task created today.</param>
public sealed record TaskTemplateDto(Guid Id, string Name, long DepartmentId, string DepartmentName, bool CanManage, TaskTemplateContent Content,
    TaskTemplateSuggestion Suggested, string? RepeatKind, int? RepeatDay, DateOnly? NextRun, string? SavedByName, TaskTemplateRunDto? LastRun);
public sealed record TaskTemplateSuggestion(string Title, DateOnly StartDate, DateOnly? DueDate);
public sealed record TaskTemplateRunDto(DateOnly Date, bool Failed, Guid? TaskId);

public interface ITaskTemplates
{
    Task<IReadOnlyList<TaskTemplateDto>> GetAsync(Guid actorUserId, DateOnly today, CancellationToken cancellationToken);
    /// <param name="id">Null creates a template.</param>
    Task<TaskCreateResult> SaveAsync(Guid actorUserId, Guid? id, SaveTaskTemplateRequest request, DateOnly today, CancellationToken cancellationToken);
    Task<TaskCommandResult> DeleteAsync(Guid actorUserId, Guid id, CancellationToken cancellationToken);
    /// <summary>Creates the tasks due by today that do not exist yet, and returns how many. After downtime only the latest day of each schedule is made up.</summary>
    Task<int> RunAsync(DateOnly today, CancellationToken cancellationToken);
}

public static class TaskSchedule
{
    public const string Weekly = "weekly", Monthly = "monthly";

    public static bool IsValid(string? kind, int? day) => (kind, day) is (Weekly, >= 1 and <= 7) or (Monthly, >= 1 and <= 31);

    /// <summary>The last scheduled day that is not after the given one.</summary>
    public static DateOnly Latest(string kind, int day, DateOnly on)
    {
        if (kind == Weekly) return on.AddDays(-(((int)on.DayOfWeek + 6) % 7 + 1 - day + 7) % 7);
        var inMonth = InMonth(on, day);
        return inMonth <= on ? inMonth : InMonth(on.AddMonths(-1), day);
    }

    /// <summary>The first scheduled day that is not before the given one.</summary>
    public static DateOnly Next(string kind, int day, DateOnly from)
    {
        if (kind == Weekly) return Latest(kind, day, from.AddDays(6));
        var inMonth = InMonth(from, day);
        return inMonth >= from ? inMonth : InMonth(new DateOnly(from.Year, from.Month, 1).AddMonths(1), day);
    }

    private static DateOnly InMonth(DateOnly month, int day) => new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));

    /// <summary>Replaces {ngày}, {tuần}, {tháng} and {tháng trước}, so repeated tasks can be told apart.</summary>
    public static string FillTitle(string title, DateOnly day)
    {
        static string Month(DateOnly value) => value.ToString("MM/yyyy", CultureInfo.InvariantCulture);
        var filled = title.Trim()
            .Replace("{ngày}", day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{tuần}", ISOWeek.GetWeekOfYear(day.ToDateTime(default)).ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{tháng trước}", Month(day.AddMonths(-1)), StringComparison.OrdinalIgnoreCase)
            .Replace("{tháng}", Month(day), StringComparison.OrdinalIgnoreCase);
        return filled.Length > 300 ? filled[..300] : filled;
    }
}

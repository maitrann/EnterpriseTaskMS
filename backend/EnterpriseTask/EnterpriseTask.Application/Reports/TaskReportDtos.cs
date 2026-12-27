using System.ComponentModel.DataAnnotations;

namespace EnterpriseTask.Application.Reports;

/// <summary>Whole days in Vietnam time, both ends included.</summary>
public sealed class TaskReportQuery : IValidatableObject
{
    public const int MaxDays = 366;

    [Required] public DateOnly? From { get; set; }
    [Required] public DateOnly? To { get; set; }
    [Range(1, long.MaxValue)] public long? DepartmentId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (From > To) yield return new("From must not be after To.", [nameof(To)]);
        else if (From is { } from && To is { } to && to.DayNumber - from.DayNumber >= MaxDays)
            yield return new($"A report covers at most {MaxDays} days.", [nameof(To)]);
    }
}

/// <param name="Created">Tasks created in the period.</param>
/// <param name="Completed">Tasks completed in the period = OnTime + Late + NoDeadline.</param>
/// <param name="OnTime">Completed on or before the due date.</param>
/// <param name="Open">Open now, whenever the task was created.</param>
/// <param name="Overdue">Open now and past the due date.</param>
public sealed record TaskReportFigures(int Created, int Completed, int OnTime, int Late, int NoDeadline, int Open, int Overdue)
{
    /// <summary>Percentage of work with a deadline that was completed in time; null when there was none.</summary>
    public int? OnTimeRate => OnTime + Late == 0 ? null : (int)Math.Round(100m * OnTime / (OnTime + Late), MidpointRounding.AwayFromZero);
}

public sealed record TaskReportPeriod(DateOnly Start, DateOnly End, int Created, int Completed);
public sealed record TaskReportGroup(string? Id, string Name, string? DepartmentName, TaskReportFigures Figures);

/// <param name="Interval">"week" (Monday first) or "month"; the first and last period may be partial.</param>
public sealed record TaskReportDto(
    DateOnly From, DateOnly To, DateOnly Today, string Interval,
    TaskReportFigures Totals,
    IReadOnlyList<TaskReportPeriod> Trend,
    IReadOnlyList<TaskReportGroup> Departments,
    IReadOnlyList<TaskReportGroup> People);

public sealed record TaskReportRow(
    string Code, string Title, string? Department, string? Assignee, string? Status, string? Priority,
    DateOnly Created, DateOnly? Due, DateOnly? Completed, int Progress);

public interface ITaskReportQueries
{
    Task<TaskReportDto> GetAsync(Guid actorUserId, TaskReportQuery query, DateOnly today, CancellationToken cancellationToken);
    /// <summary>The same report as a workbook, with the tasks behind it.</summary>
    Task<byte[]> ExportAsync(Guid actorUserId, TaskReportQuery query, DateOnly today, CancellationToken cancellationToken);
}

public static class ReportPeriods
{
    private const int LongestWeeklyReport = 100;

    public static string IntervalFor(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber < LongestWeeklyReport ? "week" : "month";

    /// <summary>Consecutive periods without gaps, so quiet weeks show as zero.</summary>
    public static IEnumerable<(DateOnly Start, DateOnly End)> Split(DateOnly from, DateOnly to)
    {
        var weekly = IntervalFor(from, to) == "week";
        for (var start = from; start <= to;)
        {
            var end = weekly
                ? start.AddDays(6 - ((int)start.DayOfWeek + 6) % 7)
                : new DateOnly(start.Year, start.Month, DateTime.DaysInMonth(start.Year, start.Month));
            if (end > to) end = to;
            yield return (start, end);
            start = end.AddDays(1);
        }
    }
}
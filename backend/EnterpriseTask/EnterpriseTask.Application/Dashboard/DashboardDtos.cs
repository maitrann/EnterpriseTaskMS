namespace EnterpriseTask.Application.Dashboard;

/// <summary>
/// Task metrics over everything the reader may open (archived tasks excluded).
/// Total = Open + Completed + Cancelled, and Open = Overdue + DueSoon + OnTrack.
/// </summary>
/// <param name="Open">Not completed, closed or cancelled.</param>
/// <param name="Overdue">Open and past the due date, or explicitly in the overdue status.</param>
/// <param name="DueSoon">Open, not overdue, due today or within the next two days.</param>
/// <param name="OnTrack">Every other open task, including those without a due date.</param>
public sealed record DashboardTaskMetricsDto(
    int Total,
    int Open,
    int Completed,
    int Cancelled,
    int Overdue,
    int DueSoon,
    int OnTrack);

public sealed record DashboardSpotlightTaskDto(
    Guid Id,
    string Code,
    string Title,
    string? Description,
    long? PriorityId,
    int Progress,
    DateOnly? DueDate,
    bool IsOverdue);

public sealed record DashboardSummaryDto(
    DateOnly Today,
    DashboardTaskMetricsDto Tasks,
    IReadOnlyList<DashboardSpotlightTaskDto> Spotlight);

public interface IDashboardQueries
{
    Task<DashboardSummaryDto> GetSummaryAsync(Guid actorUserId, DateOnly today, CancellationToken cancellationToken);
}
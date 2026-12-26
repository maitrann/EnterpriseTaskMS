namespace EnterpriseTask.Application.Projects;

public sealed record ProjectDto(
    Guid Id,
    string? Code,
    string Name,
    string? Description,
    long? DepartmentId,
    Guid? OwnerId,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? Status,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    // Counted by the server over every task of the project the reader may open, not over one page.
    int TaskCount,
    int ActiveTasks,
    int CompletedTasks,
    int OverdueTasks,
    // Average progress without cancelled tasks; null when the project has nothing to measure.
    int? Progress);

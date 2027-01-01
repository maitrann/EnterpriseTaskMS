using System.ComponentModel.DataAnnotations;
using EnterpriseTask.Domain.Tasks;

namespace EnterpriseTask.Application.Tasks;

/// <summary>Level: unknown, low, medium, high, or finished when there is no deadline left to miss.</summary>
public sealed record TaskRiskDto(string Level, IReadOnlyList<SuggestionReason> Reasons);

public sealed record TaskAtRiskDto(
    Guid Id, string Code, string Title, DateOnly DueDate, int Progress, string? AssigneeName, string Level, IReadOnlyList<SuggestionReason> Reasons);

/// <summary>What the form holds so far. TaskId only when an existing task is being changed.</summary>
public sealed class TaskSuggestionQuery
{
    public Guid? TaskId { get; init; }
    [Range(1, long.MaxValue)] public long? DepartmentId { get; init; }
    [StringLength(100)] public string? TaskType { get; init; }
    public DateOnly? DueDate { get; init; }
    [StringLength(60)] public string? UrgencyLevel { get; init; }
    /// <summary>Left out of the answer: the person the work is being taken from.</summary>
    public Guid? ExcludeUserId { get; init; }
}

/// <param name="Assignees">Null when this reader may not assign, or no usable department is chosen.</param>
public sealed record TaskSuggestionsDto(IReadOnlyList<AssigneeSuggestion>? Assignees, PrioritySuggestion? Priority);

public sealed record SimilarTaskDto(Guid Id, string Code, string Title, long? StatusId, DateOnly? DueDate, string? AssigneeName);

public sealed class SimilarTaskQuery
{
    [Required, StringLength(300, MinimumLength = 2)] public string Text { get; init; } = "";
    /// <summary>duplicate: open tasks whose title says the same. typing: any task the text may have meant.</summary>
    [RegularExpression("^(duplicate|typing)$")] public string Mode { get; init; } = "duplicate";
}

/// <summary>Rule-based advice. Reads only; every number comes from tasks the reader may open.</summary>
public interface ITaskSuggestions
{
    /// <summary>Null when the task does not exist for this reader.</summary>
    Task<TaskRiskDto?> GetRiskAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken);

    /// <summary>Tasks that are not late yet but likely to be, the most likely first.</summary>
    Task<IReadOnlyList<TaskAtRiskDto>> GetAtRiskAsync(Guid actorUserId, CancellationToken cancellationToken);

    /// <summary>At most three tasks, the closest first.</summary>
    Task<IReadOnlyList<SimilarTaskDto>> FindSimilarAsync(Guid actorUserId, SimilarTaskQuery query, CancellationToken cancellationToken);

    /// <summary>Null when TaskId does not exist for this reader.</summary>
    Task<TaskSuggestionsDto?> SuggestAsync(Guid actorUserId, TaskSuggestionQuery query, CancellationToken cancellationToken);
}

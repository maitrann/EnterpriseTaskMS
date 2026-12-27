using System.ComponentModel.DataAnnotations;

namespace EnterpriseTask.Application.Tasks;

public sealed class TaskListQuery : IValidatableObject
{
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    [StringLength(200)] public string? Search { get; set; }
    [Range(1, long.MaxValue)] public long? DepartmentId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? AssigneeId { get; set; }
    [Range(1, long.MaxValue)] public long? PriorityId { get; set; }
    public long[] StatusIds { get; set; } = [];
    [StringLength(120)] public string? Tag { get; set; }
    /// <summary>"overdue" or "soon" (today and the next two days), as counted on the dashboard.</summary>
    public string? Due { get; set; }
    public DateOnly? DueFrom { get; set; }
    public DateOnly? DueTo { get; set; }
    public string Sort { get; set; } = "createdAt";
    public string Direction { get; set; } = "desc";
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (DueFrom > DueTo) yield return new("DueFrom must not exceed DueTo.", [nameof(DueTo)]);
        if (Due is not (null or "overdue" or "soon")) yield return new("Unsupported due filter.", [nameof(Due)]);
        if (StatusIds.Length > 9 || StatusIds.Any(id => id < 1 || id > 9)) yield return new("Invalid status IDs.", [nameof(StatusIds)]);
        if (!new[] { "createdAt", "updatedAt", "dueDate", "title", "priority", "progress" }.Contains(Sort)) yield return new("Unsupported sort.", [nameof(Sort)]);
        if (Direction is not ("asc" or "desc")) yield return new("Unsupported direction.", [nameof(Direction)]);
    }
}

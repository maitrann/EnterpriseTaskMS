using System.ComponentModel.DataAnnotations;

namespace EnterpriseTask.Application.Common;

public sealed class ScopedListQuery : IValidatableObject
{
    [Range(1,int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1,100)] public int PageSize { get; set; } = 25;
    [StringLength(200)] public string? Search { get; set; }
    [Range(1,long.MaxValue)] public long? DepartmentId { get; set; }
    public Guid? OwnerId { get; set; }
    [StringLength(50)] public string? Status { get; set; }
    [StringLength(50)] public string? Type { get; set; }
    [StringLength(50)] public string? Priority { get; set; }
    public DateOnly? DueFrom { get; set; }
    public DateOnly? DueTo { get; set; }
    public string Sort { get; set; } = "createdAt";
    public string Direction { get; set; } = "desc";
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if(DueFrom>DueTo) yield return new("Invalid date range.",[nameof(DueTo)]);
        if(Sort is not ("createdAt" or "updatedAt" or "title" or "dueDate")) yield return new("Unsupported sort.",[nameof(Sort)]);
        if(Direction is not ("asc" or "desc")) yield return new("Unsupported direction.",[nameof(Direction)]);
    }
}

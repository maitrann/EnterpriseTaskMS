using System.ComponentModel.DataAnnotations;
using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Application.Projects;

/// <param name="Code">Left empty, the server gives the next DA- number.</param>
/// <param name="ExpectedRevision">Required when changing a project.</param>
public sealed record SaveProjectRequest(
    [StringLength(60)] string? Code,
    [Required, StringLength(240)] string Name,
    [StringLength(4000)] string? Description,
    [Required, Range(1, long.MaxValue)] long? DepartmentId,
    Guid? OwnerId,
    DateOnly? StartDate,
    DateOnly? EndDate,
    [Required, RegularExpression("planning|active|on_hold|completed|cancelled")] string Status,
    [MaxLength(200)] Guid[]? MemberIds,
    string? ExpectedRevision) : IValidatableObject
{
    public bool IsEnded => Status is "completed" or "cancelled";

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (EndDate < StartDate) yield return new("The end date is before the start date.", [nameof(EndDate)]);
    }
}

public enum SaveProjectOutcome { Saved, NotFound, Forbidden, Changed, CodeTaken, OpenTasks, UnknownPerson, UnknownDepartment }

public sealed record SaveProjectResult(SaveProjectOutcome Outcome, Guid? Id = null);

/// <summary>
/// Leaders create projects in the departments they work with. They, and whoever leads or created the project, change it.
/// Projects are never deleted: tasks and history point to them. They end instead, once no task is open.
/// </summary>
public interface IProjectCommands
{
    Task<bool> CanCreateAsync(Guid actorUserId, CancellationToken cancellationToken);
    /// <param name="id">Null creates a project.</param>
    Task<SaveProjectResult> SaveAsync(UserScope scope, Guid? id, SaveProjectRequest request, CancellationToken cancellationToken);
}

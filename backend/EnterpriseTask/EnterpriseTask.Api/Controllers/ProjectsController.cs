using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Projects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
[Route("api/projects")]
public sealed class ProjectsController(
    IProjectQueries projectQueries,
    IProjectCommands projectCommands,
    ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListPage<ProjectDto>>> Get([FromQuery] ScopedListQuery query, CancellationToken cancellationToken)
    {
        return Ok(await projectQueries.GetProjectsAsync(currentUser.GetRequiredScope(), query, cancellationToken));
    }

    [HttpGet("permissions")]
    public async Task<IActionResult> GetPermissions(CancellationToken cancellationToken)
        => Ok(new { canCreate = await projectCommands.CanCreateAsync(currentUser.GetRequiredScope().UserId, cancellationToken) });

    [HttpPost]
    [EnableRateLimiting("ApiMutation")]
    public Task<IActionResult> Create(SaveProjectRequest request, CancellationToken cancellationToken) => SaveAsync(null, request, cancellationToken);

    [HttpPut("{id:guid}")]
    [EnableRateLimiting("ApiMutation")]
    public Task<IActionResult> Update(Guid id, SaveProjectRequest request, CancellationToken cancellationToken) => SaveAsync(id, request, cancellationToken);

    private async Task<IActionResult> SaveAsync(Guid? id, SaveProjectRequest request, CancellationToken cancellationToken)
    {
        var result = await projectCommands.SaveAsync(currentUser.GetRequiredScope(), id, request, cancellationToken);
        return result.Outcome switch
        {
            SaveProjectOutcome.Saved => Ok(new { id = result.Id }),
            SaveProjectOutcome.NotFound => NotFound(),
            SaveProjectOutcome.Forbidden => Forbid(),
            // The screen words the message from the reason.
            var outcome => Problem(statusCode: StatusCodes.Status409Conflict, title: "Project not saved", type: $"project:{outcome}")
        };
    }
}

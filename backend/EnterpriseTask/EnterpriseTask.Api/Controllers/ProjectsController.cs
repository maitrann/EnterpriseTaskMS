using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Projects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseTask.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
[Route("api/projects")]
public sealed class ProjectsController(
    IProjectQueries projectQueries,
    ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListPage<ProjectDto>>> Get([FromQuery] ScopedListQuery query, CancellationToken cancellationToken)
    {
        return Ok(await projectQueries.GetProjectsAsync(currentUser.GetRequiredScope(), query, cancellationToken));
    }
}

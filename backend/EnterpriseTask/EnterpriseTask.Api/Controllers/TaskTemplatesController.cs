using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

/// <summary>Templates of the departments the user belongs to. Whoever assigns work there writes them.</summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
[Route("api/task-templates")]
public sealed class TaskTemplatesController(ITaskTemplates templates, ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TaskTemplateDto>>> Get(CancellationToken cancellationToken)
        => currentUser.TryGetUserId(out var userId) ? Ok(await templates.GetAsync(userId, BusinessDate.Today(), cancellationToken)) : Unauthorized();

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicyNames.TaskAssign)]
    [EnableRateLimiting("ApiMutation")]
    public Task<IActionResult> Create(SaveTaskTemplateRequest request, CancellationToken cancellationToken) => SaveAsync(null, request, cancellationToken);

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskAssign)]
    [EnableRateLimiting("ApiMutation")]
    public Task<IActionResult> Update(Guid id, SaveTaskTemplateRequest request, CancellationToken cancellationToken) => SaveAsync(id, request, cancellationToken);

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskAssign)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
        => currentUser.TryGetUserId(out var userId) ? Answer(await templates.DeleteAsync(userId, id, cancellationToken)) : Unauthorized();

    private async Task<IActionResult> SaveAsync(Guid? id, SaveTaskTemplateRequest request, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return Answer((await templates.SaveAsync(userId, id, request, BusinessDate.Today(), cancellationToken)).Result);
    }

    private IActionResult Answer(TaskCommandResult result) => result switch
    {
        TaskCommandResult.Success => NoContent(),
        TaskCommandResult.Forbidden => Forbid(),
        TaskCommandResult.NotFound => NotFound(),
        _ => Problem(statusCode: StatusCodes.Status409Conflict, title: "Template not saved", detail: "A person, project or priority in the template is no longer available.")
    };
}

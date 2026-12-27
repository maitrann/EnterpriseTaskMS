using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

/// <summary>Saved filters of the signed-in user, and the column limits of a department.</summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
[Route("api/task-board")]
public sealed class TaskBoardController(ITaskBoardSettings settings, ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet("views")]
    public async Task<ActionResult<IReadOnlyList<SavedTaskViewDto>>> GetViews(CancellationToken cancellationToken)
        => currentUser.TryGetUserId(out var userId) ? Ok(await settings.GetViewsAsync(userId, cancellationToken)) : Unauthorized();

    [HttpPost("views")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult<SavedTaskViewDto>> SaveView(SaveTaskViewRequest request, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        var saved = await settings.SaveViewAsync(userId, request, cancellationToken);
        return saved is null
            ? Problem(statusCode: StatusCodes.Status409Conflict, title: "Too many saved views", detail: $"At most {ITaskBoardSettings.MaxViews} views can be saved.")
            : Ok(saved);
    }

    [HttpDelete("views/{id:guid}")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> DeleteView(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return await settings.DeleteViewAsync(userId, id, cancellationToken) ? NoContent() : NotFound();
    }

    [HttpGet("limits")]
    public async Task<ActionResult<TaskColumnLimitsDto>> GetLimits([FromQuery] long departmentId, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        var limits = await settings.GetLimitsAsync(userId, departmentId, cancellationToken);
        return limits is null ? Forbid() : Ok(limits);
    }

    [HttpPut("limits")]
    [Authorize(Policy = AuthorizationPolicyNames.TaskAssign)]
    [EnableRateLimiting("ApiMutation")]
    public async Task<IActionResult> SetLimit(SetTaskColumnLimitRequest request, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return await settings.SetLimitAsync(userId, request, cancellationToken) switch
        {
            TaskCommandResult.Success => NoContent(),
            TaskCommandResult.Forbidden => Forbid(),
            _ => NotFound()
        };
    }
}

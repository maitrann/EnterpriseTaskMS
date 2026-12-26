using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseTask.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
[Route("api/dashboard")]
public sealed class DashboardController(IDashboardQueries dashboard, ICurrentUserContext currentUser) : ControllerBase
{
    /// <summary>Task totals and the most urgent open tasks, limited to what the signed-in user may read.</summary>
    [HttpGet("summary")]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return Ok(await dashboard.GetSummaryAsync(userId, BusinessDate.Today(), cancellationToken));
    }
}
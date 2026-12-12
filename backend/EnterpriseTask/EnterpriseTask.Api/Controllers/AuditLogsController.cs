using EnterpriseTask.Application.Audit;
using EnterpriseTask.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseTask.Api.Controllers;

/// <summary>
/// System audit log (P2-03). Admins see every row; managers see rows of their own and scoped
/// departments; directors and everyone else are refused (owner decision 2026-12-12).
/// </summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.AuditReader)]
[Route("api/audit-logs")]
public sealed class AuditLogsController(IAuditQueries auditQueries, ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> Get([FromQuery] AuditLogQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var actorUserId)) return Unauthorized();
        if (query.Validate() is { } error) return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["query"] = [error] }));
        return Ok(await auditQueries.GetAuditLogsAsync(actorUserId, query, cancellationToken));
    }
}

using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

/// <summary>For admins, directors and managers; each report counts only the tasks its reader may open.</summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.DepartmentDataReader)]
[Route("api/reports")]
public sealed class ReportsController(ITaskReportQueries reports, ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet("tasks")]
    public async Task<ActionResult<TaskReportDto>> GetTasks([FromQuery] TaskReportQuery query, CancellationToken cancellationToken)
        => currentUser.TryGetUserId(out var userId)
            ? Ok(await reports.GetAsync(userId, query, BusinessDate.Today(), cancellationToken))
            : Unauthorized();

    [HttpGet("tasks/export")]
    [EnableRateLimiting("ApiMutation")]
    public async Task<ActionResult> ExportTasks([FromQuery] TaskReportQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        var file = await reports.ExportAsync(userId, query, BusinessDate.Today(), cancellationToken);
        Response.Headers.CacheControl = "private, no-store";
        return File(file, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"bao-cao-cong-viec-{query.From:yyyyMMdd}-{query.To:yyyyMMdd}.xlsx");
    }
}
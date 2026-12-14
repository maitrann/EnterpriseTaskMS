using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseTask.Api.Controllers;

/// <summary>
/// The signed-in user's own notifications (P2-04). There is no way to address another user's
/// rows: every call is bound to the token's user id, and a foreign id answers 404.
/// </summary>
[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController(INotificationService notifications, ICurrentUserContext currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationDto>>> Get([FromQuery] NotificationQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        if (query.Validate() is { } error) return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["query"] = [error] }));
        return Ok(await notifications.GetAsync(userId, query, cancellationToken));
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountDto>> UnreadCount(CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return Ok(new UnreadCountDto(await notifications.GetUnreadCountAsync(userId, cancellationToken)));
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return await notifications.MarkReadAsync(userId, id, cancellationToken) ? NoContent() : NotFound();
    }

    [HttpPost("read-all")]
    public async Task<ActionResult<MarkAllReadResultDto>> MarkAllRead(CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetUserId(out var userId)) return Unauthorized();
        return Ok(new MarkAllReadResultDto(await notifications.MarkAllReadAsync(userId, cancellationToken)));
    }
}

using EnterpriseTask.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace EnterpriseTask.Api.Realtime;

/// <summary>
/// Realtime channel for P2-04. Server-to-client only: the client never sends a target user.
/// Each connection joins exactly one group derived from its validated token, so an event for
/// user A can only reach connections authenticated as user A.
/// </summary>
[Authorize]
public sealed class NotificationsHub : Hub<INotificationsClient>
{
    public const string Path = "/hubs/notifications";

    public static string GroupFor(Guid userId) => $"user:{userId:N}";

    public override async Task OnConnectedAsync()
    {
        if (!ClaimsPrincipalScopeReader.TryGetUserId(Context.User, out var userId))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(userId));
        await base.OnConnectedAsync();
    }
}

/// <summary>Messages carry ids only; the client reloads content through the REST API (one source of truth).</summary>
public interface INotificationsClient
{
    Task NotificationCreated(NotificationCreatedEvent payload);

    /// <summary>Some task changed. Empty on purpose, so sending it to everyone reveals nothing about hidden tasks.</summary>
    Task TasksChanged();
}

public sealed record NotificationCreatedEvent(Guid Id);

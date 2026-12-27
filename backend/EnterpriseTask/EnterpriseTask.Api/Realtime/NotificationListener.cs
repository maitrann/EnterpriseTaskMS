using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace EnterpriseTask.Api.Realtime;

/// <summary>
/// Bridges database-created notifications to SignalR (P2-04 commit 2). Migration 0010 calls
/// pg_notify('etms_notifications', {userId,id}) for each new row; PostgreSQL delivers it only after
/// the business transaction commits, so a rolled-back change never reaches a client.
/// Uses one dedicated session connection (LISTEN needs a session, not a transaction-pooled one):
/// <c>Notifications:Realtime:ListenConnectionString</c>, falling back to the default connection.
/// If the connection drops, it reconnects with backoff; clients also refresh their count on reconnect
/// and poll every 60 s, so a missed event only delays the badge.
/// </summary>
public sealed class NotificationListener(
    IHubContext<NotificationsHub, INotificationsClient> hub,
    IConfiguration configuration,
    ILogger<NotificationListener> logger) : BackgroundService
{
    public const string Channel = "etms_notifications";
    /// <summary>Migration 0012 signals here, without content, when a task changes.</summary>
    public const string TasksChannel = "etms_tasks";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Notifications:Realtime:Enabled", true)) return;
        var connectionString = configuration["Notifications:Realtime:ListenConnectionString"];
        if (string.IsNullOrWhiteSpace(connectionString)) connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            logger.LogWarning("Realtime notifications disabled: no database connection configured.");
            return;
        }

        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            KeepAlive = 30,
            Pooling = false,
            ApplicationName = "etms-notification-listener"
        };
        var delay = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = new NpgsqlConnection(builder.ConnectionString);
                connection.Notification += (_, e) => { if (e.Channel == TasksChannel) ForwardTasksChanged(); else Forward(e.Payload); };
                await connection.OpenAsync(stoppingToken);
                await using (var listen = new NpgsqlCommand($"LISTEN {Channel}; LISTEN {TasksChannel};", connection))
                {
                    await listen.ExecuteNonQueryAsync(stoppingToken);
                }
                logger.LogInformation("Listening for notification events.");
                delay = TimeSpan.FromSeconds(1);
                while (!stoppingToken.IsCancellationRequested)
                {
                    await connection.WaitAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Never log the connection string; the exception message from Npgsql does not contain it.
                logger.LogWarning(ex, "Notification listener lost its connection; retrying in {Delay}.", delay);
                try { await Task.Delay(delay, stoppingToken); } catch (OperationCanceledException) { return; }
                delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
            }
        }
    }

    private void ForwardTasksChanged() => _ = hub.Clients.All.TasksChanged()
        .ContinueWith(t => logger.LogWarning(t.Exception, "Could not push a task change signal."), TaskContinuationOptions.OnlyOnFaulted);

    private void Forward(string payload)
    {
        if (!TryParse(payload, out var userId, out var notificationId)) return;
        _ = hub.Clients.Group(NotificationsHub.GroupFor(userId))
            .NotificationCreated(new NotificationCreatedEvent(notificationId))
            .ContinueWith(t => logger.LogWarning(t.Exception, "Could not push a notification event."), TaskContinuationOptions.OnlyOnFaulted);
    }

    public static bool TryParse(string payload, out Guid userId, out Guid notificationId)
    {
        userId = notificationId = Guid.Empty;
        try
        {
            using var json = JsonDocument.Parse(payload);
            return json.RootElement.TryGetProperty("userId", out var u) && u.TryGetGuid(out userId)
                && json.RootElement.TryGetProperty("id", out var i) && i.TryGetGuid(out notificationId);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

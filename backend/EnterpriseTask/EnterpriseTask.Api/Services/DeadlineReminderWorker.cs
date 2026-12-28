using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Notifications;

namespace EnterpriseTask.Api.Services;

/// <summary>
/// Scans for deadlines at startup and then at a fixed interval. Keeps no state of its own: the database
/// remembers what was sent, so a restart, a failed round or a second instance never repeats a reminder,
/// and the first scan after downtime sends whatever still applies that day.
/// </summary>
public sealed class DeadlineReminderWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<DeadlineReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = configuration.GetSection("Notifications:Reminders");
        if (!settings.GetValue("Enabled", true)) return;
        var startHour = settings.GetValue("StartHour", 8);
        var soonDays = Math.Max(0, settings.GetValue("SoonDays", 3));
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, settings.GetValue("IntervalMinutes", 15))), clock);
        try
        {
            do
            {
                if (ScanDay(clock.GetUtcNow(), startHour) is { } today) 
                {
                    await ScanAsync("task", (reminders, token) => reminders.SendAsync(today, soonDays, token), stoppingToken);
                    await ScanAsync("request", (reminders, token) => reminders.SendForRequestsAsync(clock.GetUtcNow(), token), stoppingToken);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    /// <summary>The business day to scan for, or null before working hours in Vietnam.</summary>
    public static DateOnly? ScanDay(DateTimeOffset now, int startHour)
        => BusinessDate.ToLocal(now).Hour >= startHour ? BusinessDate.From(now) : null;

    private async Task ScanAsync(string kind, Func<IDeadlineReminderService, CancellationToken, Task<int?>> send, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            using var scope = scopes.CreateScope();
            var sent = await send(scope.ServiceProvider.GetRequiredService<IDeadlineReminderService>(), timeout.Token);
            if (sent > 0) logger.LogInformation("Sent {Count} {Kind} deadline reminders.", sent, kind);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            // Nothing is lost: the next round finds the same tasks again.
            logger.LogWarning(exception, "The {Kind} deadline reminder scan failed; retrying at the next interval.", kind);
        }
    }
}

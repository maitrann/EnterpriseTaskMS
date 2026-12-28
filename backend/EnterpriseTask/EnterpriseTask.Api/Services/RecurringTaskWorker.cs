using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Tasks;

namespace EnterpriseTask.Api.Services;

/// <summary>Creates the tasks of recurring templates, at startup and then at a fixed interval. The database remembers which days are done.</summary>
public sealed class RecurringTaskWorker(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, ILogger<RecurringTaskWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = configuration.GetSection("Tasks:Recurring");
        if (!settings.GetValue("Enabled", true)) return;
        var startHour = settings.GetValue("StartHour", 6);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, settings.GetValue("IntervalMinutes", 15))), clock);
        try
        {
            do
            {
                if (DeadlineReminderWorker.ScanDay(clock.GetUtcNow(), startHour) is { } today) await RunAsync(today, stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task RunAsync(DateOnly today, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            using var scope = scopes.CreateScope();
            var created = await scope.ServiceProvider.GetRequiredService<ITaskTemplates>().RunAsync(today, timeout.Token);
            if (created > 0) logger.LogInformation("Created {Count} recurring tasks for {Day}.", created, today);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
        catch (Exception exception) { logger.LogWarning(exception, "Recurring task round failed; retrying at the next interval."); }
    }
}

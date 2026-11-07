using EnterpriseTask.Application.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
namespace EnterpriseTask.Api.Services;

// Bounded reconciliation, no external scheduling infrastructure or general job framework.
public sealed class AttachmentCleanupWorker(IServiceScopeFactory scopes, ILogger<AttachmentCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while(await timer.WaitForNextTickAsync(stoppingToken))
            {
                using var scope=scopes.CreateScope();
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);timeout.CancelAfter(TimeSpan.FromSeconds(60));
                try { await scope.ServiceProvider.GetRequiredService<ITaskAttachmentService>().CleanupAsync(timeout.Token); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                catch { logger.LogWarning("Attachment reconciliation deferred; storage/database unavailable or schema not yet current."); }
            }
        }
        catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { }
    }
}

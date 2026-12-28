using EnterpriseTask.Application.Notifications;
using EnterpriseTask.Infrastructure.Persistence;

namespace EnterpriseTask.Infrastructure.Notifications;

/// <summary>The rules live in emit_deadline_reminders (migrations 0011 and 0015), next to the other notification writers.</summary>
public sealed class PostgresDeadlineReminderService(ApplicationDbContext dbContext) : PostgresCommandBase(dbContext), IDeadlineReminderService
{
    public Task<int?> SendAsync(DateOnly today, int soonDays, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(
            () => ExecuteScalarAsync<int?>("SELECT public.emit_deadline_reminders(@today, @soonDays);",
                [("@today", today), ("@soonDays", soonDays)], cancellationToken),
            cancellationToken);

    public Task<int?> SendForRequestsAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => ExecuteInTransactionAsync(
            () => ExecuteScalarAsync<int?>("SELECT public.emit_request_reminders(@now);", [("@now", now.ToUniversalTime())], cancellationToken),
            cancellationToken);
}

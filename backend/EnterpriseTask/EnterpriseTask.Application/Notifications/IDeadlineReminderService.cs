namespace EnterpriseTask.Application.Notifications;

public interface IDeadlineReminderService
{
    /// <summary>
    /// Creates the reminders due on <paramref name="today"/> that were not sent yet. Safe to repeat.
    /// Returns how many were created, or null when another instance is already scanning.
    /// </summary>
    Task<int?> SendAsync(DateOnly today, int soonDays, CancellationToken cancellationToken);
}

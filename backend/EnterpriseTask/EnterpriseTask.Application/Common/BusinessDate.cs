namespace EnterpriseTask.Application.Common;

/// <summary>
/// Calendar day used for deadlines. Due dates are plain dates entered in Vietnam (UTC+7, no
/// daylight saving), so "today" must not depend on the time zone of the server or the database.
/// </summary>
public static class BusinessDate
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateOnly Today() => From(DateTimeOffset.UtcNow);

    public static DateOnly From(DateTimeOffset instant) => DateOnly.FromDateTime(ToLocal(instant).DateTime);

    public static DateTimeOffset ToLocal(DateTimeOffset instant) => instant.ToOffset(Offset);
}
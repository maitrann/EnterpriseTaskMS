namespace EnterpriseTask.Application.Audit;

/// <summary>
/// Per-request metadata that is copied into every audit row written inside a database
/// transaction of the request (see migration 0009 and the transaction interceptor).
/// </summary>
public interface IAuditRequestContext
{
    Guid? CorrelationId { get; }

    string? ClientIp { get; }

    string? UserAgent { get; }
}

public sealed class AuditRequestContext : IAuditRequestContext
{
    public const int MaxUserAgentLength = 300;

    public Guid? CorrelationId { get; private set; }

    public string? ClientIp { get; private set; }

    public string? UserAgent { get; private set; }

    public void Set(Guid correlationId, string? clientIp, string? userAgent)
    {
        CorrelationId = correlationId;
        ClientIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();
        UserAgent = string.IsNullOrWhiteSpace(userAgent)
            ? null
            : userAgent.Trim()[..Math.Min(userAgent.Trim().Length, MaxUserAgentLength)];
    }
}

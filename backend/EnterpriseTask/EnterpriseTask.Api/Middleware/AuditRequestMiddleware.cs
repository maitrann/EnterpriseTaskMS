using EnterpriseTask.Application.Audit;

namespace EnterpriseTask.Api.Middleware;

/// <summary>
/// Gives every request one correlation id (returned as X-Correlation-Id) and records the
/// client IP and user agent for audit rows. The IP is the connection's remote address; no
/// forwarded header is trusted because forwarded-header handling is not configured.
/// </summary>
public sealed class AuditRequestMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context, AuditRequestContext auditContext)
    {
        var correlationId = Guid.NewGuid();
        auditContext.Set(
            correlationId,
            context.Connection.RemoteIpAddress?.ToString(),
            context.Request.Headers.UserAgent.ToString());
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId.ToString();
            return Task.CompletedTask;
        });
        await next(context);
    }
}

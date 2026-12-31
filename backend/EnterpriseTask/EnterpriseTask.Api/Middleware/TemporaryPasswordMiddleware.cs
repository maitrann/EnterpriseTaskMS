namespace EnterpriseTask.Api.Middleware;

/// <summary>Whoever signed in with a password an administrator chose may do nothing but replace it.</summary>
public sealed class TemporaryPasswordMiddleware(RequestDelegate next)
{
    public const string ClaimType = "etms:must_change_password";

    public Task InvokeAsync(HttpContext context)
    {
        if (!context.User.HasClaim(claim => claim.Type == ClaimType) || context.Request.Path.StartsWithSegments("/api/auth")) return next(context);
        return Results.Problem(statusCode: StatusCodes.Status403Forbidden, type: "account:MustChangePassword", title: "Hãy đổi mật khẩu tạm trước khi tiếp tục.").ExecuteAsync(context);
    }
}

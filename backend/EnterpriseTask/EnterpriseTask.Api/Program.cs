using EnterpriseTask.Api.Auth;
using EnterpriseTask.Api.Middleware;
using EnterpriseTask.Application.Auth;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHostedService<EnterpriseTask.Api.Services.AttachmentCleanupWorker>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<EnterpriseTask.Api.Services.DeadlineReminderWorker>();
builder.Services.AddHostedService<EnterpriseTask.Api.Services.RecurringTaskWorker>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<EnterpriseTask.Api.Realtime.NotificationListener>();
builder.Services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());

var jwtSecret = GetRequiredConfiguration(builder.Configuration, "Jwt:Secret");
var jwtIssuer = GetRequiredConfiguration(builder.Configuration, "Jwt:Issuer");
var jwtAudience = GetRequiredConfiguration(builder.Configuration, "Jwt:Audience");
if (Encoding.UTF8.GetByteCount(jwtSecret) < 32)
{
    throw new InvalidOperationException("Jwt:Secret must be at least 32 UTF-8 bytes for HMAC-SHA256 signing.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromMinutes(2)
        };
        options.Events = new JwtBearerEvents
        {
            // P2-04: browsers cannot set headers on WebSockets, so the hub (and only the hub)
            // accepts the access token from the query string.
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken)
                    && context.HttpContext.Request.Path.StartsWithSegments(EnterpriseTask.Api.Realtime.NotificationsHub.Path))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                if (!ClaimsPrincipalScopeReader.TryGetUserId(context.Principal, out var userId))
                {
                    context.Fail("Missing authenticated user id.");
                    return;
                }

                var validator = context.HttpContext.RequestServices.GetRequiredService<IUserSessionValidator>();
                var state = await validator.CheckAsync(
                    userId,
                    ClaimsPrincipalScopeReader.GetRoleCodes(context.Principal!),
                    context.HttpContext.RequestAborted);
                if (state == UserSessionState.Invalid)
                {
                    context.Fail("The authenticated user session is no longer valid.");
                }
                else if (state == UserSessionState.MustChangePassword)
                {
                    context.Principal!.AddIdentity(new([new(TemporaryPasswordMiddleware.ClaimType, "true")]));
                }
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicyNames.AuthenticatedUser, policy =>
        policy.RequireAuthenticatedUser());
    options.AddPolicy(AuthorizationPolicyNames.AdminOnly, policy =>
        policy.RequireRole(RoleCodes.Admin));
    options.AddPolicy(AuthorizationPolicyNames.ElevatedDataReader, policy =>
        policy.RequireRole(RoleCodes.Admin, RoleCodes.Director));
    // P2-03: system audit log readers (directors excluded by owner decision 2026-12-12).
    options.AddPolicy(AuthorizationPolicyNames.AuditReader, policy =>
        policy.RequireRole(RoleCodes.Admin, RoleCodes.Manager));
    options.AddPolicy(AuthorizationPolicyNames.DepartmentDataReader, policy =>
        policy.RequireRole(RoleCodes.Admin, RoleCodes.Director, RoleCodes.Manager));
    AddPermissionPolicy(options, AuthorizationPolicyNames.TaskCreate, PermissionCodes.TaskCreate);
    AddPermissionPolicy(options, AuthorizationPolicyNames.TaskUpdate, PermissionCodes.TaskUpdate);
    AddPermissionPolicy(options, AuthorizationPolicyNames.TaskAssign, PermissionCodes.TaskAssign);
    AddPermissionPolicy(options, AuthorizationPolicyNames.CommentCreate, PermissionCodes.CommentCreate);
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddConcurrencyLimiter("AttachmentUpload", limiter =>
    {
        limiter.PermitLimit = 4;
        limiter.QueueLimit = 0;
    });
    options.AddPolicy("AuthLogin", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.AddPolicy("ApiMutation", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            // Per signed-in user, so colleagues behind one office address do not share a limit.
            ClaimsPrincipalScopeReader.TryGetUserId(context.User, out var userId)
                ? "user:" + userId
                : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy
            .WithOrigins("http://localhost:4200", "https://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Enterprise Task Management API",
        Version = "v1",
        Description = "Internal API for task, project, department, and inter-department request workflows."
    });

    options.TagActionsBy(api =>
    {
        var controllerName = api.ActionDescriptor.RouteValues["controller"];
        return [controllerName ?? "API"];
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste a JWT access token returned by POST /api/auth/login."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Enterprise Task Management API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "Enterprise Task Management API";
        options.DisplayRequestDuration();
        options.EnableTryItOutByDefault();
        options.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.None);
    });

    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.UseHttpsRedirection();

app.UseCors("Frontend");

app.UseMiddleware<EnterpriseTask.Api.Middleware.AuditRequestMiddleware>();

app.UseAuthentication();
app.UseMiddleware<TemporaryPasswordMiddleware>();
// After authentication, because the mutation limit is counted per user.
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
// Connections end when the access token expires; the client reconnects with a fresh token.
app.MapHub<EnterpriseTask.Api.Realtime.NotificationsHub>(EnterpriseTask.Api.Realtime.NotificationsHub.Path,
    options => options.CloseOnAuthenticationExpiration = true);

app.Run();

static string GetRequiredConfiguration(IConfiguration configuration, string key)
{
    var value = configuration[key];
    if (string.IsNullOrWhiteSpace(value))
    {
        throw new InvalidOperationException($"Missing required configuration '{key}'.");
    }

    return value;
}

static void AddPermissionPolicy(AuthorizationOptions options, string policyName, string permissionCode)
{
    options.AddPolicy(policyName, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new PermissionRequirement(permissionCode));
    });
}

// Expose the real entry point to WebApplicationFactory without replacing auth middleware.
public partial class Program { }

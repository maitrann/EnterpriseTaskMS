using EnterpriseTask.Application.Audit;
using EnterpriseTask.Application.Auth;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Dashboard;
using EnterpriseTask.Application.Reports;
using EnterpriseTask.Infrastructure.Reports;
using EnterpriseTask.Application.Departments;
using EnterpriseTask.Application.Development;
using EnterpriseTask.Application.InterDepartmentRequests;
using EnterpriseTask.Application.Projects;
using EnterpriseTask.Application.Roles;
using EnterpriseTask.Application.Tasks;
using EnterpriseTask.Application.Users;
using EnterpriseTask.Infrastructure.Audit;
using EnterpriseTask.Application.Notifications;
using EnterpriseTask.Infrastructure.Notifications;
using EnterpriseTask.Infrastructure.Auth;
using EnterpriseTask.Infrastructure.Dashboard;
using EnterpriseTask.Infrastructure.Departments;
using EnterpriseTask.Infrastructure.Development;
using EnterpriseTask.Infrastructure.InterDepartmentRequests;
using EnterpriseTask.Infrastructure.Persistence;
using EnterpriseTask.Infrastructure.Projects;
using EnterpriseTask.Infrastructure.Roles;
using EnterpriseTask.Infrastructure.Tasks;
using EnterpriseTask.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseTask.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool enableDetailedErrors)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration.GetConnectionString("Default");

        var databaseConnection = DatabaseConnectionOptions.From(connectionString);
        services.AddSingleton(databaseConnection);

        services.AddScoped<AuditRequestContext>();
        services.AddScoped<IAuditRequestContext>(provider => provider.GetRequiredService<AuditRequestContext>());
        services.AddScoped(provider => new AuditTransactionInterceptor(
            provider.GetRequiredService<IAuditRequestContext>(),
            provider.GetService<ICurrentUserContext>()));

        services.AddDbContext<ApplicationDbContext>((provider, options) =>
        {
            if (databaseConnection.IsConfigured)
            {
                options.UseNpgsql(databaseConnection.ConnectionString);
            }

            options.AddInterceptors(provider.GetRequiredService<AuditTransactionInterceptor>());

            if (enableDetailedErrors)
            {
                options.EnableDetailedErrors();
            }
        });

        var maxBytes = configuration["Attachments:MaxBytes"] is {} configuredLimit ? long.Parse(configuredLimit, System.Globalization.CultureInfo.InvariantCulture) : 10 * 1024 * 1024;
        if (maxBytes < 1 || maxBytes > 10 * 1024 * 1024) throw new InvalidOperationException("Attachments:MaxBytes must be between 1 and 10485760.");
        services.AddSingleton(new AttachmentLimits(maxBytes));
        services.AddHttpClient<IAttachmentStorage, SupabaseAttachmentStorage>(client => client.Timeout = TimeSpan.FromSeconds(60))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient<IIdentityProvider, SupabaseIdentityProvider>(client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IUserAccounts, PostgresUserAccounts>();
        services.AddScoped<IArchivedTasks, PostgresArchivedTasks>();
        services.AddScoped<ITaskAttachmentService, PostgresTaskAttachmentCommands>();
        services.AddScoped<IAuditQueries, PostgresAuditQueries>();
        services.AddScoped<INotificationService, PostgresNotificationService>();
        services.AddScoped<IDeadlineReminderService, PostgresDeadlineReminderService>();
        services.AddScoped<ITaskQueries, PostgresTaskQueries>();
        services.AddScoped<ITaskCommands, PostgresTaskCommands>();
        services.AddScoped<ITaskSuggestions, PostgresTaskSuggestions>();
        services.AddScoped<ITaskTemplates, PostgresTaskTemplates>();
        services.AddScoped<ITaskBoardSettings, PostgresTaskBoardSettings>();
        services.AddScoped<ITaskAccessReader, PostgresTaskAccessReader>();
        services.AddScoped<ITaskPolicyQueries, PostgresTaskPolicyQueries>();
        services.AddScoped<IPermissionChecker, PostgresPermissionChecker>();
        services.AddScoped<CreateTaskHandler>();
        services.AddScoped<UpdateTaskStatusHandler>();
        services.AddScoped<IDashboardQueries, PostgresDashboardQueries>();
        services.AddScoped<ITaskReportQueries, PostgresTaskReportQueries>();
        services.AddScoped<IDepartmentQueries, PostgresDepartmentQueries>();
        services.AddScoped<IDepartmentAdministrationCommands, PostgresDepartmentAdministrationCommands>();
        services.AddScoped<IProjectQueries, PostgresProjectQueries>();
        services.AddScoped<IProjectCommands, PostgresProjectCommands>();
        services.AddScoped<IUserQueries, PostgresUserQueries>();
        services.AddScoped<IUserAdministrationCommands, PostgresUserAdministrationCommands>();
        services.AddScoped<IRoleQueries, PostgresRoleQueries>();
        services.AddScoped<IInterDepartmentRequestQueries, PostgresInterDepartmentRequestQueries>();
        services.AddScoped<IInterDepartmentRequestCommands, PostgresInterDepartmentRequestCommands>();
        services.AddScoped<IInterDepartmentRequestPolicyQueries, PostgresInterDepartmentRequestPolicyQueries>();
        services.AddScoped<AssignInterRequestOwnerHandler>();
        services.AddScoped<IAuthService, JwtAuthService>();
        services.AddScoped<IUserSessionValidator, PostgresUserSessionValidator>();
        services.AddScoped<IDatabaseHealthCheck, PostgresDatabaseHealthCheck>();
        services.AddScoped<IDatabaseMigrator, PostgresDatabaseMigrator>();
        services.AddScoped<IDatabaseSeeder, DatabaseSeeder>();

        return services;
    }
}

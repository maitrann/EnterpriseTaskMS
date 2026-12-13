using System.Data.Common;
using EnterpriseTask.Application.Audit;
using EnterpriseTask.Application.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EnterpriseTask.Infrastructure.Audit;

/// <summary>
/// When a command opens a database transaction, copy the authenticated actor, the request
/// correlation id, client IP and user agent into transaction-local PostgreSQL settings.
/// The audit_logs normalising trigger (migration 0009) reads them, so every audit row of the
/// transaction is attributed and correlated without changing each command. Settings are
/// transaction-local (is_local = true): they never leak to another request on a pooled connection.
/// </summary>
public sealed class AuditTransactionInterceptor(
    IAuditRequestContext auditContext,
    ICurrentUserContext? currentUser = null) : DbTransactionInterceptor
{
    internal const string Sql = """
        SELECT set_config('app.correlation_id', @correlationId, true),
               set_config('app.client_ip', @clientIp, true),
               set_config('app.user_agent', @userAgent, true),
               CASE WHEN @actor <> '' THEN set_config('request.jwt.claim.sub', @actor, true) END;
        """;

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection, result);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return result;
    }

    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result)
    {
        using var command = CreateCommand(connection, result);
        command.ExecuteNonQuery();
        return result;
    }

    private DbCommand CreateCommand(DbConnection connection, DbTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Sql;
        Add(command, "@correlationId", auditContext.CorrelationId?.ToString() ?? string.Empty);
        Add(command, "@clientIp", auditContext.ClientIp ?? string.Empty);
        Add(command, "@userAgent", auditContext.UserAgent ?? string.Empty);
        Add(command, "@actor", currentUser is not null && currentUser.TryGetUserId(out var actor) ? actor.ToString() : string.Empty);
        return command;
    }

    private static void Add(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}

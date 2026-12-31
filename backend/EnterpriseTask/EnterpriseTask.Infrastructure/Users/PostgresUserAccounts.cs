using EnterpriseTask.Application.Users;
using EnterpriseTask.Infrastructure.Auth;
using EnterpriseTask.Infrastructure.Persistence;
using Npgsql;

namespace EnterpriseTask.Infrastructure.Users;

public sealed class PostgresUserAccounts(ApplicationDbContext dbContext, IIdentityProvider identity) : PostgresCommandBase(dbContext), IUserAccounts
{
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<AccountOutcome> ChangeOwnPasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var email = await ExecuteScalarAsync<string>("SELECT email FROM profiles WHERE id = @id AND is_active;", [("@id", userId)], cancellationToken);
        if (email is null) return AccountOutcome.NotFound;
        if (request.NewPassword == request.CurrentPassword) return AccountOutcome.SamePassword;
        try
        {
            if (await identity.VerifyPasswordAsync(email, request.CurrentPassword, cancellationToken) != userId) return AccountOutcome.WrongPassword;
        }
        catch (HttpRequestException) { return AccountOutcome.Unavailable; }
        return await SetPasswordAsync(userId, request.NewPassword, "user.password_changed", Clean(request.RefreshToken), false, cancellationToken);
    }

    public async Task<AccountOutcome> ResetPasswordAsync(Guid actorUserId, Guid userId, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        // Changing one's own password asks for the current one.
        if (actorUserId == userId) return AccountOutcome.OwnAccount;
        if (!await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM profiles WHERE id = @id);", [("@id", userId)], cancellationToken)) return AccountOutcome.NotFound;
        return await SetPasswordAsync(userId, request.NewPassword, "user.password_reset", null, true, cancellationToken);
    }

    // Sessions end and the change is logged first; both are undone when the password is not accepted.
    private async Task<AccountOutcome> SetPasswordAsync(Guid userId, string password, string action, string? keepToken, bool temporary, CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteInTransactionAsync(async () =>
            {
                await EndSessionsAsync(userId, keepToken, cancellationToken);
                await ExecuteAsync("UPDATE profiles SET must_change_password = @temporary WHERE id = @id;", [("@id", userId), ("@temporary", temporary)], cancellationToken);
                await ExecuteAsync("INSERT INTO audit_logs(action, entity_name, entity_id, department_id) SELECT @action, 'user', id::text, department_id FROM profiles WHERE id = @id;",
                    [("@id", userId), ("@action", action)], cancellationToken);
                var outcome = await identity.SetPasswordAsync(userId, password, cancellationToken);
                return outcome == IdentityOutcome.Done ? AccountOutcome.Saved : throw new RefusedException(outcome == IdentityOutcome.Unavailable ? AccountOutcome.Unavailable : AccountOutcome.PasswordRefused);
            }, cancellationToken);
        }
        catch (RefusedException refused) { return refused.Outcome; }
    }

    private Task<int> EndSessionsAsync(Guid userId, string? keepToken, CancellationToken cancellationToken)
        => ExecuteAsync(
            """
            UPDATE auth_refresh_sessions SET revoked_at = now()
            WHERE user_id = @id AND revoked_at IS NULL AND family_id IS DISTINCT FROM (SELECT family_id FROM auth_refresh_sessions WHERE token_hash = @keep AND user_id = @id);
            """, [("@id", userId), ("@keep", keepToken is null ? "" : JwtAuthService.HashRefreshToken(keepToken))], cancellationToken);

    public async Task<(AccountOutcome Outcome, Guid? Id)> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        Guid? created = null;
        try
        {
            return (AccountOutcome.Saved, await ExecuteInTransactionAsync(async () =>
            {
                if (await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM profiles WHERE lower(email) = @email);", [("@email", email)], cancellationToken)) throw new RefusedException(AccountOutcome.EmailTaken);
                await CheckAsync(null, request.EmployeeCode, request.DepartmentId, cancellationToken);
                if (!await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM roles WHERE id = @role);", [("@role", request.RoleId)], cancellationToken)) throw new RefusedException(AccountOutcome.UnknownRole);

                // Two systems, one of them outside this transaction: an account that cannot be completed here is taken back below.
                var (outcome, id) = await identity.CreateAsync(email, request.Password, request.FullName.Trim(), cancellationToken);
                if (outcome != IdentityOutcome.Done) throw new RefusedException(outcome switch
                {
                    IdentityOutcome.EmailTaken => AccountOutcome.EmailTaken, IdentityOutcome.PasswordRefused => AccountOutcome.PasswordRefused, _ => AccountOutcome.Unavailable
                });
                created = id;
                await ExecuteAsync(
                    """
                    INSERT INTO profiles(id, email, full_name, employee_code, job_title, department_id, must_change_password) VALUES (@id, @email, @name, @code, @job, @department, TRUE)
                    ON CONFLICT (id) DO UPDATE SET email = excluded.email, full_name = excluded.full_name, employee_code = excluded.employee_code, job_title = excluded.job_title,
                      department_id = excluded.department_id, must_change_password = TRUE, updated_at = now();
                    INSERT INTO audit_logs(action, entity_name, entity_id, new_value, department_id)
                    VALUES ('user.created', 'user', @id::text, jsonb_build_object('email', @email::text, 'fullName', @name::text, 'employeeCode', @code::text, 'jobTitle', @job::text), @department);
                    INSERT INTO user_roles(user_id, role_id) VALUES (@id, @role) ON CONFLICT DO NOTHING;
                    """,
                    [("@id", id), ("@email", email), ("@name", request.FullName.Trim()), ("@code", Clean(request.EmployeeCode)), ("@job", Clean(request.JobTitle)),
                     ("@department", request.DepartmentId), ("@role", request.RoleId)], cancellationToken);
                return id;
            }, cancellationToken));
        }
        catch (RefusedException refused) { return (refused.Outcome, null); }
        catch (Exception exception)
        {
            if (created is { } orphan) await identity.DeleteAsync(orphan, CancellationToken.None);
            // Two administrators typed the same employee code at the same moment.
            if (exception is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) return (AccountOutcome.EmployeeCodeTaken, null);
            throw;
        }
    }

    public async Task<AccountOutcome> UpdateAsync(Guid userId, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteInTransactionAsync(async () =>
            {
                var current = await QueryAsync("SELECT department_id FROM profiles WHERE id = @id FOR UPDATE;", reader => reader.GetNullableInt64("department_id"), [("@id", userId)], cancellationToken);
                if (current.Count == 0) return AccountOutcome.NotFound;
                var moves = current[0] != request.DepartmentId;
                await CheckAsync(userId, request.EmployeeCode, moves ? request.DepartmentId : null, cancellationToken);
                if (moves && await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM departments WHERE manager_id = @id AND is_active AND id IS DISTINCT FROM @department::bigint);",
                        [("@id", userId), ("@department", request.DepartmentId)], cancellationToken)) return AccountOutcome.HeadsDepartment;
                await ExecuteAsync(
                    """
                    WITH before AS (SELECT * FROM profiles WHERE id = @id)
                    INSERT INTO audit_logs(action, entity_name, entity_id, old_value, new_value, department_id)
                    SELECT 'user.updated', 'user', id::text,
                      jsonb_build_object('fullName', full_name, 'employeeCode', employee_code, 'jobTitle', job_title, 'departmentId', department_id),
                      jsonb_build_object('fullName', @name::text, 'employeeCode', @code::text, 'jobTitle', @job::text, 'departmentId', @department::bigint), @department::bigint FROM before;
                    UPDATE profiles SET full_name = @name, employee_code = @code, job_title = @job, department_id = @department, updated_at = now() WHERE id = @id;
                    """,
                    [("@id", userId), ("@name", request.FullName.Trim()), ("@code", Clean(request.EmployeeCode)), ("@job", Clean(request.JobTitle)), ("@department", request.DepartmentId)], cancellationToken);
                // The access token names the department, so the person signs in again.
                if (moves) await EndSessionsAsync(userId, null, cancellationToken);
                return AccountOutcome.Saved;
            }, cancellationToken);
        }
        catch (RefusedException refused) { return refused.Outcome; }
    }

    private async Task CheckAsync(Guid? userId, string? employeeCode, long? departmentId, CancellationToken cancellationToken)
    {
        if (Clean(employeeCode) is { } code && await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM profiles WHERE lower(employee_code) = lower(@code) AND id IS DISTINCT FROM @id::uuid);",
                [("@code", code), ("@id", userId)], cancellationToken)) throw new RefusedException(AccountOutcome.EmployeeCodeTaken);
        if (departmentId is not null && !await ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM departments WHERE id = @department AND is_active);",
                [("@department", departmentId)], cancellationToken)) throw new RefusedException(AccountOutcome.UnknownDepartment);
    }

    private sealed class RefusedException(AccountOutcome outcome) : Exception { public AccountOutcome Outcome => outcome; }
}

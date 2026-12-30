using System.ComponentModel.DataAnnotations;

namespace EnterpriseTask.Application.Users;

/// <summary>Where passwords live (Supabase Auth). The application never stores or logs one.</summary>
public interface IIdentityProvider
{
    /// <summary>The user id when the password is right, otherwise null.</summary>
    Task<Guid?> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken);
    Task<(IdentityOutcome Outcome, Guid Id)> CreateAsync(string email, string password, string fullName, CancellationToken cancellationToken);
    Task<IdentityOutcome> SetPasswordAsync(Guid userId, string password, CancellationToken cancellationToken);
    Task DeleteAsync(Guid userId, CancellationToken cancellationToken);
}

public enum IdentityOutcome { Done, EmailTaken, PasswordRefused, Unavailable }

public static class PasswordRules
{
    // The upper limit is that of bcrypt, which Supabase uses.
    public const int MinLength = 8, MaxLength = 72;
}

/// <param name="RefreshToken">The session making the change stays signed in; every other one ends.</param>
public sealed record ChangePasswordRequest(
    [Required, StringLength(200)] string CurrentPassword,
    [Required, StringLength(PasswordRules.MaxLength, MinimumLength = PasswordRules.MinLength)] string NewPassword,
    string? RefreshToken);

public sealed record ResetPasswordRequest([Required, StringLength(PasswordRules.MaxLength, MinimumLength = PasswordRules.MinLength)] string NewPassword);

public sealed record CreateUserRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(200)] string FullName,
    [StringLength(80)] string? EmployeeCode,
    [StringLength(160)] string? JobTitle,
    [Range(1, long.MaxValue)] long? DepartmentId,
    [Required, Range(1, long.MaxValue)] long? RoleId,
    [Required, StringLength(PasswordRules.MaxLength, MinimumLength = PasswordRules.MinLength)] string Password);

public sealed record UpdateUserRequest(
    [Required, StringLength(200)] string FullName,
    [StringLength(80)] string? EmployeeCode,
    [StringLength(160)] string? JobTitle,
    [Range(1, long.MaxValue)] long? DepartmentId);

public enum AccountOutcome
{
    Saved, NotFound, Unavailable, WrongPassword, SamePassword, PasswordRefused, OwnAccount, EmailTaken, EmployeeCodeTaken, UnknownDepartment, UnknownRole, HeadsDepartment
}

public interface IUserAccounts
{
    Task<AccountOutcome> ChangeOwnPasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken);
    Task<AccountOutcome> ResetPasswordAsync(Guid actorUserId, Guid userId, ResetPasswordRequest request, CancellationToken cancellationToken);
    Task<(AccountOutcome Outcome, Guid? Id)> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken);
    Task<AccountOutcome> UpdateAsync(Guid userId, UpdateUserRequest request, CancellationToken cancellationToken);
}

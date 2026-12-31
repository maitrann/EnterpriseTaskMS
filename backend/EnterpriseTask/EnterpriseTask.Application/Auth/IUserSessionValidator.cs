namespace EnterpriseTask.Application.Auth;

/// <summary>MustChangePassword: signed in with a password an administrator chose, which only serves to replace it.</summary>
public enum UserSessionState { Invalid, Valid, MustChangePassword }

public interface IUserSessionValidator
{
    Task<UserSessionState> CheckAsync(
        Guid userId,
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken);
}

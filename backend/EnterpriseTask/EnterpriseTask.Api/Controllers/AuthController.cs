using EnterpriseTask.Api.Auth;
using EnterpriseTask.Application.Auth;
using EnterpriseTask.Application.Common;
using EnterpriseTask.Application.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseTask.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService authService, IUserAccounts accounts) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthLogin")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var response = await authService.LoginAsync(request, cancellationToken);
        return response is null ? Unauthorized(new { message = "Invalid email or password." }) : Ok(response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthLogin")]
    public async Task<ActionResult<LoginResponse>> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var response = await authService.RefreshAsync(request.RefreshToken, cancellationToken);
        return response is null ? Unauthorized(new { message = "Invalid or expired refresh token." }) : Ok(response);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthLogin")]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    // Limited like signing in: it, too, tells whether a password is right.
    [HttpPost("password")]
    [Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
    [EnableRateLimiting("AuthLogin")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
        => ClaimsPrincipalScopeReader.TryGetUserId(User, out var userId) ? this.Answer(await accounts.ChangeOwnPasswordAsync(userId, request, cancellationToken)) : Unauthorized();

    [HttpGet("me")]
    [Authorize(Policy = AuthorizationPolicyNames.AuthenticatedUser)]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken cancellationToken)
    {
        if (!ClaimsPrincipalScopeReader.TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        var user = await authService.GetUserAsync(userId, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }
}

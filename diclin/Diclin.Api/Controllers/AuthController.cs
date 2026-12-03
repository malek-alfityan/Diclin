using Diclin.Api.Security;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Security;
using Diclin.Application.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Diclin.Api.Controllers;

/// <summary>
/// Sign-in for every role (Admin, Dentist, Secretary, Patient) with phone number + password.
/// Base URL: /api/v1/auth
///
/// Endpoints:
///   POST login            (anonymous) phone + password → access token (15 min) + refresh token (1 hour)
///   POST refresh          (anonymous) refresh token → new pair; the old refresh token stops working
///   POST logout           (anonymous) refresh token → that session ends (works even if the access token expired)
///   POST change-password  (staff only) → password changed, every session of the user ends.
///                          Patients cannot change their password (403): the reception sets it (PUT /api/v1/patients/{id}/password).
///   GET  me               (signed in) → who am I (id, name, role, profile ids)
///
/// login is limited to 5 attempts per minute per IP address (→ 429) to slow down password guessing.
/// refresh is not limited: refresh tokens are 64 random bytes and cannot be guessed.
/// Errors use the standard error body: 400 invalid input, 401 wrong credentials or expired session.
/// This controller only receives requests and returns responses; all rules are in AuthService.
/// </summary>
// ───── Value reference ─────
// loginDto              = phone number + password typed by the user
// refreshTokenRequest   = refresh token the client received at login/refresh
// changePasswordDto     = current password + new password + confirmation
// authResponse          = final result sent to the client: both tokens with expiry times + user info
// currentUserId         = id of the signed-in user, read from the access token ("sub" claim)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/auth")]
[Produces("application/json")]
public class AuthController(IAuthService authService, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Signs in with phone number and password.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(JwtAuthenticationSetup.LoginRateLimit)]
    [ProducesResponseType<AuthResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponseDto>> Login(LoginDto loginDto, CancellationToken cancellationToken)
    {
        var authResponse = await authService.LoginAsync(loginDto, cancellationToken);
        return Ok(authResponse);
    }

    /// <summary>Gets a new access token and refresh token. Call it before the access token expires.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponseDto>> Refresh(RefreshTokenRequestDto refreshTokenRequest, CancellationToken cancellationToken)
    {
        var authResponse = await authService.RefreshAsync(refreshTokenRequest.RefreshToken, cancellationToken);
        return Ok(authResponse);
    }

    /// <summary>Ends this session by revoking its refresh token.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshTokenRequestDto refreshTokenRequest, CancellationToken cancellationToken)
    {
        await authService.LogoutAsync(refreshTokenRequest.RefreshToken, cancellationToken);
        return NoContent();
    }

    /// <summary>Changes the signed-in user's password; all sessions are signed out.</summary>
    [HttpPost("change-password")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto changePasswordDto, CancellationToken cancellationToken)
    {
        var currentUserId = RequireCurrentUserId();
        await authService.ChangePasswordAsync(currentUserId, changePasswordDto, cancellationToken);
        return NoContent();
    }

    /// <summary>Returns the signed-in user.</summary>
    [HttpGet("me")]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken cancellationToken)
    {
        var currentUserId = RequireCurrentUserId();
        return Ok(await authService.GetCurrentUserAsync(currentUserId, cancellationToken));
    }

    /// <summary>The fallback policy already guarantees a signed-in user; this only guards a token without "sub".</summary>
    private int RequireCurrentUserId()
        => currentUser.UserId ?? throw new UnauthorizedException("Please sign in again.");
}

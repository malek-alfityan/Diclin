using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Auth;

/// <summary>
/// Sign-in business logic for the API (JWT + refresh tokens).
/// Used by: AuthController (Diclin.Api).
/// Used for: Login, getting new tokens, logout, changing password and reading the signed-in user.
/// Errors are thrown as AppException subclasses (UnauthorizedException, ValidationException...).
/// </summary>
public interface IAuthService
{
    /// <summary>Checks phone + password and returns new tokens. Wrong phone or password → UnauthorizedException.</summary>
    Task<AuthResponseDto> LoginAsync(LoginDto loginDto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges a valid refresh token for new tokens and revokes the old one (rotation).
    /// A reused (already replaced) token signs the user out of every session.
    /// </summary>
    Task<AuthResponseDto> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes one refresh token (this device/session). Unknown tokens are ignored.</summary>
    Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Changes the signed-in user's password and signs them out of every session.</summary>
    Task ChangePasswordAsync(int userId, ChangePasswordDto changePasswordDto, CancellationToken cancellationToken = default);

    /// <summary>Current data of the signed-in user (fresh from the database).</summary>
    Task<CurrentUserDto> GetCurrentUserAsync(int userId, CancellationToken cancellationToken = default);
}

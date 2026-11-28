using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Security;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Diclin.Application.Services.Auth;

/// <summary>
/// Implements sign-in with short-lived JWT access tokens (15 min) and rotating refresh tokens (1 hour).
/// Used by: AuthController through IAuthService.
/// Rules:
///   - One login for every role: phone number + password.
///   - Wrong phone, wrong password, inactive account → the same message, so attackers cannot tell which phones exist.
///   - Each refresh revokes the old refresh token and issues a new one valid for another hour.
///   - Reusing an old (already replaced) refresh token means it was probably stolen → all sessions of that user are revoked.
///   - Changing the password revokes all sessions.
/// </summary>
// ───── Value reference ─────
// signedInUser        = the User row (with its Dentist/Secretary/Patient profile) the tokens are created for
// storedRefreshToken  = the RefreshToken row found by the hash of the token the client sent
// newRefreshToken     = (Token, TokenHash): Token goes to the client, TokenHash is saved in the database
// authResponse        = final result returned to the controller (both tokens + user info)
public class AuthService(
    IUserRepository userRepository,
    IRefreshTokenRepository refreshTokenRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator,
    IRefreshTokenFactory refreshTokenFactory,
    IOptions<JwtSettings> jwtOptions,
    ILogger<AuthService> logger) : IAuthService
{
    /// <summary>Same message for every failed login (no hint whether the phone exists).</summary>
    public const string InvalidLoginMessage = "Invalid phone number or password.";

    /// <summary>Message for a refresh token that is unknown, expired or revoked.</summary>
    public const string InvalidRefreshTokenMessage = "Your session has expired. Please sign in again.";

    private readonly JwtSettings _jwtSettings = jwtOptions.Value;

    public async Task<AuthResponseDto> LoginAsync(LoginDto loginDto, CancellationToken cancellationToken = default)
    {
        var signedInUser = await userRepository.GetByPhoneWithProfilesAsync(loginDto.PhoneNumber, cancellationToken);

        if (signedInUser is null || !signedInUser.CanLogin
            || !passwordHasher.VerifyPassword(signedInUser, signedInUser.PasswordHash!, loginDto.Password))
        {
            logger.LogWarning("Failed login attempt for phone ending in {PhoneSuffix}", PhoneSuffix(loginDto.PhoneNumber));
            throw new UnauthorizedException(InvalidLoginMessage);
        }

        var authResponse = await IssueTokensAsync(signedInUser, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("User {UserId} ({Role}) signed in", signedInUser.Id, signedInUser.Role);
        return authResponse;
    }

    public async Task<AuthResponseDto> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var storedRefreshToken = await refreshTokenRepository.GetByHashAsync(refreshTokenFactory.Hash(refreshToken), cancellationToken)
            ?? throw new UnauthorizedException(InvalidRefreshTokenMessage);

        // Token was already exchanged once: someone is reusing an old token → end every session of this user
        if (storedRefreshToken.ReplacedByTokenHash is not null)
        {
            logger.LogWarning("Reuse of a replaced refresh token for user {UserId}; revoking all sessions", storedRefreshToken.UserId);
            await RevokeAllSessionsAsync(storedRefreshToken.UserId, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException(InvalidRefreshTokenMessage);
        }

        if (!storedRefreshToken.IsActive)
            throw new UnauthorizedException(InvalidRefreshTokenMessage);

        var signedInUser = await userRepository.GetByIdWithProfilesAsync(storedRefreshToken.UserId, cancellationToken);
        if (signedInUser is null || !signedInUser.CanLogin)
            throw new UnauthorizedException(InvalidRefreshTokenMessage);

        var authResponse = await IssueTokensAsync(signedInUser, cancellationToken);

        // Rotation: the old token can never be used again
        storedRefreshToken.RevokedAt = DateTime.UtcNow;
        storedRefreshToken.ReplacedByTokenHash = refreshTokenFactory.Hash(authResponse.RefreshToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return authResponse;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var storedRefreshToken = await refreshTokenRepository.GetByHashAsync(refreshTokenFactory.Hash(refreshToken), cancellationToken);
        if (storedRefreshToken is null || storedRefreshToken.RevokedAt is not null)
            return;

        storedRefreshToken.RevokedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("User {UserId} signed out", storedRefreshToken.UserId);
    }

    public async Task ChangePasswordAsync(int userId, ChangePasswordDto changePasswordDto, CancellationToken cancellationToken = default)
    {
        var signedInUser = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (signedInUser.PasswordHash is null
            || !passwordHasher.VerifyPassword(signedInUser, signedInUser.PasswordHash, changePasswordDto.CurrentPassword))
            throw new ValidationException(nameof(changePasswordDto.CurrentPassword), "Current password is incorrect.");

        signedInUser.PasswordHash = passwordHasher.HashPassword(signedInUser, changePasswordDto.NewPassword);

        // A new password must end every existing session (e.g. on a lost phone)
        await RevokeAllSessionsAsync(userId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("User {UserId} changed password; all sessions revoked", userId);
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        var signedInUser = await userRepository.GetByIdWithProfilesAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        return ToCurrentUserDto(signedInUser);
    }

    /// <summary>Creates a new access token + refresh token pair and stages the refresh token for saving.</summary>
    private async Task<AuthResponseDto> IssueTokensAsync(User signedInUser, CancellationToken cancellationToken)
    {
        var accessToken = jwtTokenGenerator.CreateAccessToken(signedInUser);
        var newRefreshToken = refreshTokenFactory.Create();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.RefreshTokenMinutes);

        await refreshTokenRepository.AddAsync(new RefreshToken
        {
            UserId = signedInUser.Id,
            TokenHash = newRefreshToken.TokenHash,
            ExpiresAt = refreshTokenExpiresAt
        }, cancellationToken);

        return new AuthResponseDto
        {
            AccessToken = accessToken.Token,
            AccessTokenExpiresAt = accessToken.ExpiresAt,
            RefreshToken = newRefreshToken.Token,
            RefreshTokenExpiresAt = refreshTokenExpiresAt,
            User = ToCurrentUserDto(signedInUser)
        };
    }

    private async Task RevokeAllSessionsAsync(int userId, CancellationToken cancellationToken)
    {
        var revokedAt = DateTime.UtcNow;
        foreach (var activeToken in await refreshTokenRepository.GetActiveByUserAsync(userId, cancellationToken))
            activeToken.RevokedAt = revokedAt;
    }

    // Phase 5 replaces this with an AutoMapper profile
    private static CurrentUserDto ToCurrentUserDto(User user) => new()
    {
        UserId = user.Id,
        FullName = user.FullName,
        Role = user.Role,
        DentistId = user.Dentist?.Id,
        IsHeadDentist = user.Dentist?.IsHeadDentist ?? false,
        SecretaryId = user.Secretary?.Id,
        PatientId = user.Patient?.Id
    };

    /// <summary>Last 3 digits only, so full phone numbers never appear in the logs.</summary>
    private static string PhoneSuffix(string phoneNumber)
        => phoneNumber.Length <= 3 ? "***" : phoneNumber[^3..];
}

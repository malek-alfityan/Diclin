using Diclin.Domain.Entities;
using Diclin.Domain.Enums;

namespace Diclin.Application.Interfaces.Security;

/// <summary>
/// Creates signed JWT access tokens. Implemented in Infrastructure (JwtTokenGenerator).
/// Used by: AuthService after a successful login or refresh.
/// Used for: Giving the client a short-lived token that proves who it is.
/// </summary>
public interface IJwtTokenGenerator
{
    /// <summary>Builds an access token for <paramref name="user"/> (its Dentist/Secretary/Patient profile must be loaded).</summary>
    AccessTokenResult CreateAccessToken(User user);
}

/// <summary>Access token text and its expiry time (UTC).</summary>
public record AccessTokenResult(string Token, DateTime ExpiresAt);

/// <summary>
/// Creates random refresh tokens and hashes them. Implemented in Infrastructure (RefreshTokenFactory).
/// Used by: AuthService.
/// Used for: Refresh tokens that cannot be guessed; only their hash is saved in the database.
/// </summary>
public interface IRefreshTokenFactory
{
    /// <summary>Returns a new random token (sent to the client) and its hash (saved in the database).</summary>
    (string Token, string TokenHash) Create();

    /// <summary>Hash of a token sent back by the client, to look it up in the database.</summary>
    string Hash(string token);
}

/// <summary>
/// Hashes and checks passwords. Implemented in Infrastructure (ASP.NET Core Identity PasswordHasher).
/// Used by: AuthService (login, change password); later user management.
/// Used for: Never storing or comparing plain-text passwords.
/// </summary>
public interface IPasswordHasher
{
    string HashPassword(User user, string password);

    /// <summary>true when <paramref name="password"/> matches the stored hash.</summary>
    bool VerifyPassword(User user, string passwordHash, string password);
}

/// <summary>
/// The signed-in user of the current request, read from the JWT claims. Implemented in Api (CurrentUserService).
/// Used by: Application services for permission checks (e.g. a dentist sees only own appointments).
/// Used for: Knowing who is calling without passing user ids from controllers.
/// All values are null/false for anonymous requests.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    int? UserId { get; }
    UserRole? Role { get; }
    int? DentistId { get; }
    int? SecretaryId { get; }
    int? PatientId { get; }
    bool IsHeadDentist { get; }
}

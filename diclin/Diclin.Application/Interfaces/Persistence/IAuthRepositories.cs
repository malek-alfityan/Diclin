using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// User queries needed by sign-in. Implemented in Infrastructure (UserRepository).
/// Used by: AuthService.
/// Used for: Loading a user together with the profile (Dentist/Secretary/Patient) the JWT claims need.
/// </summary>
public interface IUserRepository : IGenericRepository<User>
{
    /// <summary>User by login phone number with profiles loaded, or null. Tracked.</summary>
    Task<User?> GetByPhoneWithProfilesAsync(string phoneNumber, CancellationToken cancellationToken = default);

    /// <summary>User by id with profiles loaded, or null. Tracked.</summary>
    Task<User?> GetByIdWithProfilesAsync(int userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Refresh token queries. Implemented in Infrastructure (RefreshTokenRepository).
/// Used by: AuthService (refresh, logout, change password).
/// Used for: Finding a token by its hash and revoking all sessions of a user.
/// </summary>
public interface IRefreshTokenRepository : IGenericRepository<RefreshToken>
{
    /// <summary>Token by hash, or null. Tracked so it can be revoked.</summary>
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>All not-yet-revoked, not-expired tokens of a user. Tracked.</summary>
    Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(int userId, CancellationToken cancellationToken = default);
}

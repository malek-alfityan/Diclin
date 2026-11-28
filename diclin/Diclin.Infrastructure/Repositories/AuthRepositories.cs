using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// User queries for sign-in: always loads the Dentist/Secretary/Patient profile needed for the JWT claims.
/// Used by: AuthService (through IUserRepository).
/// </summary>
public class UserRepository(ClinicDbContext dbContext) : GenericRepository<User>(dbContext), IUserRepository
{
    public Task<User?> GetByPhoneWithProfilesAsync(string phoneNumber, CancellationToken cancellationToken = default)
        => WithProfiles().FirstOrDefaultAsync(u => u.PhoneNumber == phoneNumber, cancellationToken);

    public Task<User?> GetByIdWithProfilesAsync(int userId, CancellationToken cancellationToken = default)
        => WithProfiles().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    private IQueryable<User> WithProfiles()
        => EntitySet
            .Include(u => u.Dentist)
            .Include(u => u.Secretary)
            .Include(u => u.Patient);
}

/// <summary>
/// Refresh token queries: lookup by hash and the active sessions of a user.
/// Used by: AuthService (through IRefreshTokenRepository).
/// </summary>
public class RefreshTokenRepository(ClinicDbContext dbContext) : GenericRepository<RefreshToken>(dbContext), IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        => EntitySet.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return await EntitySet
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now)
            .ToListAsync(cancellationToken);
    }
}

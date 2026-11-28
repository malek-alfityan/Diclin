using System.Security.Cryptography;
using System.Text;
using Diclin.Application.Interfaces.Security;
using Microsoft.IdentityModel.Tokens;

namespace Diclin.Infrastructure.Security;

/// <summary>
/// Creates cryptographically random refresh tokens and their SHA-256 hashes.
/// Used by: AuthService (through IRefreshTokenFactory).
/// Used for: Tokens that cannot be guessed; the database stores only the hash, so a database leak does not leak sessions.
/// </summary>
public class RefreshTokenFactory : IRefreshTokenFactory
{
    /// <summary>64 random bytes ≈ 86 URL-safe characters.</summary>
    private const int TokenSizeInBytes = 64;

    public (string Token, string TokenHash) Create()
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(TokenSizeInBytes));
        return (token, Hash(token));
    }

    public string Hash(string token)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

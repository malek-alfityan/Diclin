namespace Diclin.Application.Common.Security;

/// <summary>
/// JWT and refresh-token settings, read from appsettings → "Jwt".
/// Used by: Token generator (Infrastructure), AuthService (Application), JWT validation (Api).
/// Used for: One place for issuer, audience, signing key and token lifetimes.
/// SecretKey is a secret: it lives in appsettings.Development.json (git-ignored) or an environment variable, never in Git.
/// </summary>
public class JwtSettings
{
    /// <summary>Configuration section name in appsettings.</summary>
    public const string SectionName = "Jwt";

    /// <summary>Minimum key length (bytes) for HMAC-SHA256 signing.</summary>
    public const int MinimumSecretKeyLength = 32;

    /// <summary>Who issues the token (this API).</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>Who the token is meant for (the clinic front-ends).</summary>
    public string Audience { get; set; } = string.Empty;

    /// <summary>Signing key, at least 32 characters.</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>Access token lifetime. Short, because it cannot be revoked before it expires.</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Refresh token lifetime (1 hour). Renewed on every refresh, so only idle users are signed out.</summary>
    public int RefreshTokenMinutes { get; set; } = 60;
}

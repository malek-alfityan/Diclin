using System.Text;
using System.Threading.RateLimiting;
using Diclin.Application.Common.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Diclin.Api.Security;

/// <summary>
/// Registers everything the API needs to accept JWT access tokens.
/// Used by: Diclin.Api Program.cs.
/// Used for:
///   - Validating "Authorization: Bearer ..." on every request (signature, issuer, audience, expiry).
///   - (The signed-in user, ICurrentUser, is registered in Infrastructure for both hosts.)
///   - Limiting login attempts per IP address to slow down password guessing.
/// Missing/invalid token → 401, wrong role → 403; both get the standard error body (ProblemDetailsSetup).
/// </summary>
// ───── Value reference ─────
// jwtSettings     = values from appsettings → "Jwt" (issuer, audience, key, lifetimes)
// LoginRateLimit  = name of the rate-limit policy put on the login endpoint
public static class JwtAuthenticationSetup
{
    /// <summary>Rate-limit policy name for login: [EnableRateLimiting(JwtAuthenticationSetup.LoginRateLimit)].</summary>
    public const string LoginRateLimit = "login";

    /// <summary>Allowed login attempts per IP address per minute.</summary>
    public const int LoginAttemptsPerMinute = 5;

    public static IServiceCollection AddDiclinJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSettings = configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // Keep claim names exactly as written in the token ("sub", "role"...)
                options.MapInboundClaims = false;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
                    // Only the algorithm we sign with: a token signed any other way ("none", RSA tricks) is refused
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    // Default is 5 minutes; keep expiry close to the real 15 minutes
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = ClinicClaimTypes.Name,
                    RoleClaimType = ClinicClaimTypes.Role
                };
            });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginRateLimit, httpContext => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = LoginAttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });

        return services;
    }
}

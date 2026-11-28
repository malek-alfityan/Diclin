using System.Security.Claims;
using System.Text;
using Diclin.Application.Common.Security;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Diclin.Infrastructure.Security;

/// <summary>
/// Creates HMAC-SHA256 signed JWT access tokens with the user's id, role and profile ids as claims.
/// Used by: AuthService (through IJwtTokenGenerator).
/// Used for: Short-lived (15 min) proof of identity that the API validates on every request.
/// </summary>
// ───── Value reference ─────
// claims        = facts about the user written into the token (id, name, role, profile ids)
// expiresAt     = UTC time after which the API rejects the token
// signedToken   = final token text returned to the client
public class JwtTokenGenerator(IOptions<JwtSettings> jwtOptions) : IJwtTokenGenerator
{
    private readonly JwtSettings _jwtSettings = jwtOptions.Value;

    public AccessTokenResult CreateAccessToken(User user)
    {
        var claims = new List<Claim>
        {
            new(ClinicClaimTypes.UserId, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClinicClaimTypes.Name, user.FullName),
            new(ClinicClaimTypes.Role, user.Role.ToString())
        };

        if (user.Dentist is not null)
        {
            claims.Add(new Claim(ClinicClaimTypes.DentistId, user.Dentist.Id.ToString()));
            claims.Add(new Claim(ClinicClaimTypes.IsHeadDentist, user.Dentist.IsHeadDentist ? "true" : "false"));
        }
        if (user.Secretary is not null)
            claims.Add(new Claim(ClinicClaimTypes.SecretaryId, user.Secretary.Id.ToString()));
        if (user.Patient is not null)
            claims.Add(new Claim(ClinicClaimTypes.PatientId, user.Patient.Id.ToString()));

        var expiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenMinutes);

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSettings.SecretKey));

        var signedToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _jwtSettings.Issuer,
            Audience = _jwtSettings.Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256)
        });

        return new AccessTokenResult(signedToken, expiresAt);
    }
}

using System.Security.Claims;
using Diclin.Application.Common.Security;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace Diclin.Infrastructure.Security;

/// <summary>
/// Reads the signed-in user from the claims of the current HTTP request (JWT in the API, cookie in the MVC portals).
/// Used by: Application services through ICurrentUser (they never touch HttpContext themselves).
/// Used for: Permission checks such as "a dentist sees only own appointments unless head dentist".
/// Returns null/false values for anonymous requests.
/// </summary>
// ───── Value reference ─────
// principal = the user built by JWT validation (claims from the token); empty for anonymous requests
public class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public int? UserId => ReadInt(ClinicClaimTypes.UserId);

    public UserRole? Role => Enum.TryParse<UserRole>(Principal?.FindFirstValue(ClinicClaimTypes.Role), out var role) ? role : null;

    public int? DentistId => ReadInt(ClinicClaimTypes.DentistId);

    public int? SecretaryId => ReadInt(ClinicClaimTypes.SecretaryId);

    public int? PatientId => ReadInt(ClinicClaimTypes.PatientId);

    public bool IsHeadDentist => Principal?.FindFirstValue(ClinicClaimTypes.IsHeadDentist) == "true";

    private int? ReadInt(string claimType)
        => int.TryParse(Principal?.FindFirstValue(claimType), out var value) ? value : null;
}

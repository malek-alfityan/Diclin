namespace Diclin.Application.Common.Security;

/// <summary>
/// Names of the custom claims written into the JWT access token.
/// Used by: Token generator (writes them), CurrentUserService in Api (reads them).
/// Used for: Knowing who the caller is without a database query on every request.
/// </summary>
public static class ClinicClaimTypes
{
    /// <summary>Standard JWT claims used for identity.</summary>
    public const string UserId = "sub";
    public const string Name = "name";

    /// <summary>UserRole name (Admin, Dentist, Secretary, Patient); used by [Authorize(Roles = ...)] and policies.</summary>
    public const string Role = "role";

    /// <summary>Dentist profile id (only for dentists).</summary>
    public const string DentistId = "dentist_id";

    /// <summary>"true" when the dentist is the head dentist (can view all dentists' appointments).</summary>
    public const string IsHeadDentist = "is_head_dentist";

    /// <summary>Secretary profile id (only for secretaries).</summary>
    public const string SecretaryId = "secretary_id";

    /// <summary>Patient profile id (only for patients).</summary>
    public const string PatientId = "patient_id";
}

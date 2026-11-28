using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

/// <summary>
/// Login form input: phone number + password. One login for all roles.
/// Used by: Everyone (login page).
/// Used for: Shared AccountController → Login (POST).
/// </summary>
public class LoginDto
{
    [Required, MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Result of a login attempt: success/error, user id, patient id (if patient), name and role.
/// Used by: AccountController after checking credentials.
/// Used for: Creating the sign-in session and redirecting to the right portal (Area).
/// </summary>
public class LoginResultDto
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public int? UserId { get; set; }
    /// <summary>Set when the role is Patient.</summary>
    public int? PatientId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public UserRole? Role { get; set; }
}

/// <summary>
/// Change-password form: current, new (strong password rules) and confirmation.
/// Used by: Any signed-in user.
/// Used for: Account → Change password.
/// </summary>
public class ChangePasswordDto
{
    [Required, DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string NewPassword { get; set; } = string.Empty;

    [Required, Compare(nameof(NewPassword)), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = string.Empty;
}

/// <summary>
/// Base class with name parts and email shared by user and patient forms.
/// Used by: Inherited by CreateUserDto, UpdateUserDto and PatientInfoDto.
/// Used for: Avoids repeating name/email fields and their validation.
/// </summary>
public abstract class PersonInfoDto
{
    [Required, MaxLength(ValidationRules.NamePartMaxLength)]
    public string FirstName { get; set; } = string.Empty;

    [MaxLength(ValidationRules.NamePartMaxLength)]
    public string? MiddleName { get; set; }

    [Required, MaxLength(ValidationRules.NamePartMaxLength)]
    public string LastName { get; set; } = string.Empty;

    [EmailAddress, MaxLength(ValidationRules.EmailMaxLength)]
    public string? Email { get; set; }
}

// ---------- Users (Admin) ----------

/// <summary>
/// Read model of a user account (no password).
/// Used by: Admin.
/// Used for: Users list and user details page.
/// </summary>
public class UserDto
{
    public int Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
    public UserRole Role { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Form input to add a staff account (Admin / Dentist / Secretary). Patients use CreatePatientDto.
/// Used by: Admin.
/// Used for: Admin area → Users → Create.
/// </summary>
public class CreateUserDto : PersonInfoDto
{
    [Required, MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string Password { get; set; } = string.Empty;

    [Required]
    public UserRole Role { get; set; }

    // Dentist only
    [MaxLength(100)]
    public string? Specialization { get; set; }

    [MaxLength(50)]
    public string? LicenseNumber { get; set; }

    // Secretary only
    public DateOnly? HireDate { get; set; }
}

/// <summary>
/// Form input to edit a staff account: name, email, login phone, optional new password, profile fields.
/// The role cannot be changed (create a new account instead); activation has its own endpoints.
/// Used by: Admin.
/// Used for: Admin area → Users → Edit.
/// </summary>
public class UpdateUserDto : PersonInfoDto
{
    [Required, MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>Leave empty to keep the current password. A new password signs the user out everywhere.</summary>
    [DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string? NewPassword { get; set; }

    // Dentist only
    [MaxLength(100)]
    public string? Specialization { get; set; }

    [MaxLength(50)]
    public string? LicenseNumber { get; set; }

    // Secretary only
    public DateOnly? HireDate { get; set; }
}

/// <summary>
/// A staff account with its profile: Dentist (specialization, license, head dentist) or Secretary (hire date).
/// Used by: Admin.
/// Used for: Staff list and staff details (users endpoints).
/// </summary>
public class StaffUserDto : UserDto
{
    public int? DentistId { get; set; }
    public string? Specialization { get; set; }
    public string? LicenseNumber { get; set; }
    public bool IsHeadDentist { get; set; }
    public int? SecretaryId { get; set; }
    public DateOnly? HireDate { get; set; }
}

/// <summary>
/// Staff list filters: role, active/inactive, plus search text (name or phone), paging and sort.
/// Used by: Admin.
/// Used for: GET users (patients are listed under /patients, not here).
/// </summary>
public class StaffSearchDto : Diclin.Application.Common.Paging.PagingParams
{
    /// <summary>Admin, Dentist or Secretary. Empty = all staff.</summary>
    public UserRole? Role { get; set; }

    /// <summary>true = active only, false = deactivated only, empty = both.</summary>
    public bool? IsActive { get; set; }
}

// ---------- JWT (Diclin.Api) ----------

/// <summary>
/// Tokens returned after login or refresh, plus who signed in.
/// Used by: API clients (front-end, mobile).
/// Used for: Response of POST auth/login and POST auth/refresh. The client sends AccessToken as
/// "Authorization: Bearer ..." and uses RefreshToken to get new tokens before AccessTokenExpiresAt.
/// </summary>
public class AuthResponseDto
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAt { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiresAt { get; set; }
    public CurrentUserDto User { get; set; } = new();
}

/// <summary>
/// Refresh token sent back by the client.
/// Used by: API clients.
/// Used for: POST auth/refresh (get new tokens) and POST auth/logout (end this session).
/// </summary>
public class RefreshTokenRequestDto
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

/// <summary>
/// The signed-in user: id, name, role and profile ids.
/// Used by: API clients.
/// Used for: Inside AuthResponseDto and GET auth/me; the front-end uses Role to choose the portal.
/// </summary>
public class CurrentUserDto
{
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public int? DentistId { get; set; }
    public bool IsHeadDentist { get; set; }
    public int? SecretaryId { get; set; }
    public int? PatientId { get; set; }
}

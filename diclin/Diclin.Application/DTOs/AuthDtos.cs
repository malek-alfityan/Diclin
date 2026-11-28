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
}

/// <summary>
/// Form input to edit a staff account; optional new password.
/// Used by: Admin.
/// Used for: Admin area → Users → Edit.
/// </summary>
public class UpdateUserDto : PersonInfoDto
{
    [Required, MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required]
    public UserRole Role { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Leave empty to keep the current password.</summary>
    [DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string? NewPassword { get; set; }
}

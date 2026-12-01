using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

using Diclin.Application.Common.Paging;

namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of a patient: names, login and notification phones, age, minor flag, guardian.
/// Used by: Secretary, Dentist; Patient for own data.
/// Used for: Patient lists, search results, and as the base of PatientDetailsDto.
/// </summary>
public class PatientDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    /// <summary>Null for a minor without a login.</summary>
    public string? PhoneNumber { get; set; }
    /// <summary>Where SMS reminders are sent (may differ from the login phone).</summary>
    public string NotificationPhoneNumber { get; set; } = string.Empty;
    public bool HasCustomNotificationPhone { get; set; }
    public string? Email { get; set; }
    public bool HasLogin { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public int Age { get; set; }
    public bool IsMinor { get; set; }
    public Gender Gender { get; set; }
    public int? GuardianId { get; set; }
    public string? GuardianName { get; set; }

    /// <summary>True when the patient is in the archive (hidden from the normal list, cannot sign in).</summary>
    public bool IsArchived { get; set; }
    public DateTime? ArchivedAt { get; set; }
}

/// <summary>
/// Full patient file: profile plus dependents, appointments, visits, plans and invoices.
/// Used by: Dentist and Secretary; Patient for own file.
/// Used for: Patient file page.
/// </summary>
public class PatientDetailsDto : PatientDto
{
    public string? ArchiveReason { get; set; }
    public string? ArchivedByName { get; set; }
    public string? MedicalHistory { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<PatientDto> Dependents { get; set; } = new();
    public List<AppointmentDto> Appointments { get; set; } = new();
    public List<TreatmentDto> Treatments { get; set; } = new();
    public List<TreatmentPlanDto> TreatmentPlans { get; set; } = new();
    public List<PatientInvoiceSummaryDto> Invoices { get; set; } = new();
}

/// <summary>
/// Base class with the patient fields shared by create and update.
/// Used by: Inherited by CreatePatientDto and UpdatePatientDto.
/// Used for: Keeps patient form fields and validation in one place.
/// </summary>
public abstract class PatientInfoDto : PersonInfoDto
{
    /// <summary>Login phone. Required for adults, optional for minors linked to a guardian (checked in the service layer).</summary>
    [MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string? PhoneNumber { get; set; }

    /// <summary>
    /// Optional. If empty: adult → login phone, minor → guardian's notification phone (set in the service layer).
    /// </summary>
    [MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string? NotificationPhoneNumber { get; set; }

    [Required]
    public DateOnly DateOfBirth { get; set; }

    [Required]
    public Gender Gender { get; set; }

    [MaxLength(1000)]
    public string? MedicalHistory { get; set; }

    /// <summary>Required when the patient is under 18 (checked in the service layer).</summary>
    public int? GuardianId { get; set; }
}

/// <summary>
/// Form input to add a patient; password optional for minors without login.
/// Used by: Secretary.
/// Used for: Secretary area → Patients → Create.
/// </summary>
public class CreatePatientDto : PatientInfoDto
{
    [DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string? Password { get; set; }
}

/// <summary>
/// Form input to edit patient data (no password).
/// Used by: Secretary; Patient for own contact data.
/// Used for: Secretary area → Patients → Edit.
/// </summary>
public class UpdatePatientDto : PatientInfoDto
{
}

/// <summary>
/// New password a secretary or admin sets for a patient (patients cannot change their own password).
/// Used by: Secretary, Admin.
/// Used for: Secretary area → Patient file → Set new password (the patient asked at the desk or by phone).
/// </summary>
public class ResetPatientPasswordDto
{
    [Required, DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// Gives an existing patient a login (phone + password), e.g. a minor who turned 18.
/// Used by: Secretary.
/// Used for: Secretary area → Patient file → Enable login.
/// </summary>
public class CreatePatientLoginDto
{
    [Required]
    public int PatientId { get; set; }

    [Required, MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    [RegularExpression(ValidationRules.PasswordPattern, ErrorMessage = ValidationRules.PasswordMessage)]
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Links a minor patient to their guardian (spec section 3).
/// Used by: Secretary.
/// Used for: Secretary area → Patient file → Link guardian.
/// </summary>
public class LinkGuardianDto
{
    [Required]
    public int PatientId { get; set; }

    [Required]
    public int GuardianId { get; set; }
}

/// <summary>
/// Search filters for patients by name or phone.
/// Used by: Secretary, Dentist.
/// Used for: Patient search box / list filters.
/// </summary>
public class PatientSearchDto : PagingParams
{
    public string? Name { get; set; }
    public string? PhoneNumber { get; set; }
}

/// <summary>
/// Why a patient is moved to the archive (e.g. moved away, no visits for years).
/// Used by: Secretary, Admin.
/// Used for: POST patients/{id}/archive. The patient is hidden from the normal list and cannot sign in until restored.
/// </summary>
public class ArchivePatientDto
{
    [MaxLength(300)]
    public string? Reason { get; set; }
}

/// <summary>
/// One person a patient can book for: the patient themself or one of their dependents (children).
/// Used by: Patient (booking form dropdown).
/// Used for: GET patients/me/family → the "book for" dropdown: my name first, then my dependents.
/// The chosen PatientId is sent as RequestAppointmentDto.PatientId (the server still checks it).
/// </summary>
public class FamilyMemberDto
{
    public int PatientId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public int Age { get; set; }

    /// <summary>True for the signed-in patient (first row), false for a dependent.</summary>
    public bool IsSelf { get; set; }
}

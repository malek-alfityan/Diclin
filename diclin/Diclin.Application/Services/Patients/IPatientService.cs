using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Patients;

/// <summary>
/// Patient registration, search and the patient file.
/// Used by: PatientsController (Diclin.Api); later the Secretary/Dentist MVC portals.
/// Errors are thrown as AppException subclasses (NotFound, Validation, Conflict, BusinessRule, Forbidden).
/// </summary>
public interface IPatientService
{
    /// <summary>Paged list of ACTIVE patients with search by name/phone and sorting. Staff only.</summary>
    Task<PagedResult<PatientDto>> SearchAsync(PatientSearchDto patientSearch, CancellationToken cancellationToken = default);

    /// <summary>Paged list of archived patients (same search options). Staff only.</summary>
    Task<PagedResult<PatientDto>> SearchArchiveAsync(PatientSearchDto patientSearch, CancellationToken cancellationToken = default);

    /// <summary>Moves a patient to the archive: hidden from the normal list, login disabled, sessions ended.</summary>
    Task<PatientDetailsDto> ArchiveAsync(int patientId, ArchivePatientDto archivePatientDto, CancellationToken cancellationToken = default);

    /// <summary>Brings an archived patient back to the normal list and re-enables the login.</summary>
    Task<PatientDetailsDto> RestoreAsync(int patientId, CancellationToken cancellationToken = default);

    /// <summary>Full patient file. Staff: any patient. Patient: own file or a dependent's file only.</summary>
    Task<PatientDetailsDto> GetFileAsync(int patientId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The signed-in patient and their active dependents, for the "book for" dropdown
    /// (my name first, then my children by first name).
    /// </summary>
    Task<IReadOnlyList<FamilyMemberDto>> GetMyFamilyAsync(CancellationToken cancellationToken = default);

    /// <summary>The signed-in patient's own file.</summary>
    Task<PatientDetailsDto> GetMyFileAsync(CancellationToken cancellationToken = default);

    /// <summary>Registers a new patient (account + medical data). Returns the new patient file.</summary>
    Task<PatientDetailsDto> CreateAsync(CreatePatientDto createPatientDto, CancellationToken cancellationToken = default);

    /// <summary>Edits a patient's personal and medical data. Returns the updated patient file.</summary>
    Task<PatientDetailsDto> UpdateAsync(int patientId, UpdatePatientDto updatePatientDto, CancellationToken cancellationToken = default);

    /// <summary>Gives an existing patient a login (phone + password).</summary>
    Task EnableLoginAsync(int patientId, CreatePatientLoginDto createPatientLoginDto, CancellationToken cancellationToken = default);

    /// <summary>Secretary/admin sets a new password for a patient who has a login; every open session of the patient ends.</summary>
    Task ResetPasswordAsync(int patientId, ResetPatientPasswordDto resetPasswordDto, CancellationToken cancellationToken = default);

    /// <summary>Links a patient (usually a minor) to a guardian patient.</summary>
    Task<PatientDetailsDto> LinkGuardianAsync(int patientId, LinkGuardianDto linkGuardianDto, CancellationToken cancellationToken = default);

    /// <summary>Sets a custom notification phone, or resets it to the default.</summary>
    Task<PatientDetailsDto> UpdateNotificationPhoneAsync(int patientId, UpdateNotificationPhoneDto updateNotificationPhoneDto, CancellationToken cancellationToken = default);
}

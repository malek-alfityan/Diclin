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
    /// <summary>Paged patient list with search by name/phone and sorting. Staff only.</summary>
    Task<PagedResult<PatientDto>> SearchAsync(PatientSearchDto patientSearch, CancellationToken cancellationToken = default);

    /// <summary>Full patient file. Staff: any patient. Patient: own file or a dependent's file only.</summary>
    Task<PatientDetailsDto> GetFileAsync(int patientId, CancellationToken cancellationToken = default);

    /// <summary>The signed-in patient's own file.</summary>
    Task<PatientDetailsDto> GetMyFileAsync(CancellationToken cancellationToken = default);

    /// <summary>Registers a new patient (account + medical data). Returns the new patient file.</summary>
    Task<PatientDetailsDto> CreateAsync(CreatePatientDto createPatientDto, CancellationToken cancellationToken = default);

    /// <summary>Edits a patient's personal and medical data. Returns the updated patient file.</summary>
    Task<PatientDetailsDto> UpdateAsync(int patientId, UpdatePatientDto updatePatientDto, CancellationToken cancellationToken = default);

    /// <summary>Gives an existing patient a login (phone + password).</summary>
    Task EnableLoginAsync(int patientId, CreatePatientLoginDto createPatientLoginDto, CancellationToken cancellationToken = default);

    /// <summary>Links a patient (usually a minor) to a guardian patient.</summary>
    Task<PatientDetailsDto> LinkGuardianAsync(int patientId, LinkGuardianDto linkGuardianDto, CancellationToken cancellationToken = default);

    /// <summary>Sets a custom notification phone, or resets it to the default.</summary>
    Task<PatientDetailsDto> UpdateNotificationPhoneAsync(int patientId, UpdateNotificationPhoneDto updateNotificationPhoneDto, CancellationToken cancellationToken = default);
}

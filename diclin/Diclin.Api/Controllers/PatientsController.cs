using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Patients;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Patients: registration, search and the patient file.
/// Base URL: /api/v1/patients
///
/// Endpoints:
///   GET  /                         (Staff)            paged list of ACTIVE patients; ?pageNumber=&amp;pageSize=&amp;searchTerm=&amp;name=&amp;phoneNumber=&amp;sortBy=&amp;sortDescending=
///   GET  /archive                  (Staff)            paged list of ARCHIVED patients (same options; sortBy also accepts archivedAt)
///   POST /{patientId}/archive      (Secretary/Admin)  move to the archive (hidden, login disabled); blocked by upcoming appointments or active dependents
///   POST /{patientId}/restore      (Secretary/Admin)  bring back from the archive
///   GET  /{patientId}              (Staff or Patient) full patient file; a patient may open only own file or a dependent's
///   GET  /me                       (Patient)          the signed-in patient's own file
///   GET  /me/family                (Patient)          me + my active dependents → the "book for" dropdown when requesting appointments
///   POST /                         (Secretary/Admin)  register a patient → 201 with the new file
///   PUT  /{patientId}              (Secretary/Admin)  edit personal and medical data
///   POST /{patientId}/login        (Secretary/Admin)  give the patient a login (phone + password)
///   PUT  /{patientId}/password     (Secretary/Admin)  set a new password the patient asked for (patients cannot change it
///                                                     themselves); ends every open session of the patient
///   PUT  /{patientId}/guardian     (Secretary/Admin)  link the patient to a guardian
///   PUT  /{patientId}/notification-phone (Secretary/Admin) set a custom notification phone or reset it
///
/// sortBy accepts: firstName (default), lastName, dateOfBirth, createdAt.
/// Patients are never deleted: their medical and financial history must be kept. Use the archive instead.
/// Archived patients' files can still be opened by staff (GET /{patientId}); editing them needs a restore first.
/// This controller only receives requests and returns responses; all rules are in PatientService.
/// </summary>
// ───── Value reference ─────
// patientId                  = id of the patient from the URL
// patientSearch              = search text, filters, page and sort sent in the query string
// pagedPatients              = final page of patients returned to the client (items + page numbers)
// patientFile                = final patient file returned to the client (data + visits, plans, invoices...)
// createPatientDto           = new patient form (account + medical data)
// updatePatientDto           = edited patient form
// createPatientLoginDto      = phone + password for a new patient login
// linkGuardianDto            = patient id + guardian id
// updateNotificationPhoneDto = custom notification phone, or reset to default
// archivePatientDto          = optional reason for moving the patient to the archive
// familyMembers              = final "book for" list returned to the patient (me first, then my dependents)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/patients")]
[Produces("application/json")]
public class PatientsController(IPatientService patientService) : ControllerBase
{
    /// <summary>Paged, searchable patient list.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<PatientDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientDto>>> Search([FromQuery] PatientSearchDto patientSearch, CancellationToken cancellationToken)
    {
        var pagedPatients = await patientService.SearchAsync(patientSearch, cancellationToken);
        return Ok(pagedPatients);
    }

    /// <summary>Paged, searchable list of archived patients.</summary>
    [HttpGet("archive")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<PatientDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientDto>>> SearchArchive([FromQuery] PatientSearchDto patientSearch, CancellationToken cancellationToken)
    {
        var pagedPatients = await patientService.SearchArchiveAsync(patientSearch, cancellationToken);
        return Ok(pagedPatients);
    }

    /// <summary>Moves the patient to the archive.</summary>
    [HttpPost("{patientId:int}/archive")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PatientDetailsDto>> Archive(int patientId, ArchivePatientDto archivePatientDto, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.ArchiveAsync(patientId, archivePatientDto, cancellationToken);
        return Ok(patientFile);
    }

    /// <summary>Brings the patient back from the archive.</summary>
    [HttpPost("{patientId:int}/restore")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientDetailsDto>> Restore(int patientId, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.RestoreAsync(patientId, cancellationToken);
        return Ok(patientFile);
    }

    /// <summary>Me + my active dependents, for the "book for" dropdown.</summary>
    [HttpGet("me/family")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<IReadOnlyList<FamilyMemberDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<FamilyMemberDto>>> GetMyFamily(CancellationToken cancellationToken)
    {
        var familyMembers = await patientService.GetMyFamilyAsync(cancellationToken);
        return Ok(familyMembers);
    }

    /// <summary>The signed-in patient's own file.</summary>
    [HttpGet("me")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PatientDetailsDto>> GetMyFile(CancellationToken cancellationToken)
    {
        var patientFile = await patientService.GetMyFileAsync(cancellationToken);
        return Ok(patientFile);
    }

    /// <summary>Full patient file.</summary>
    [HttpGet("{patientId:int}")]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PatientDetailsDto>> GetFile(int patientId, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.GetFileAsync(patientId, cancellationToken);
        return Ok(patientFile);
    }

    /// <summary>Registers a new patient.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientDetailsDto>> Create(CreatePatientDto createPatientDto, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.CreateAsync(createPatientDto, cancellationToken);
        return CreatedAtAction(nameof(GetFile), new { patientId = patientFile.Id }, patientFile);
    }

    /// <summary>Edits a patient's personal and medical data.</summary>
    [HttpPut("{patientId:int}")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientDetailsDto>> Update(int patientId, UpdatePatientDto updatePatientDto, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.UpdateAsync(patientId, updatePatientDto, cancellationToken);
        return Ok(patientFile);
    }

    /// <summary>Gives the patient a login (phone + password).</summary>
    [HttpPost("{patientId:int}/login")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> EnableLogin(int patientId, CreatePatientLoginDto createPatientLoginDto, CancellationToken cancellationToken)
    {
        await patientService.EnableLoginAsync(patientId, createPatientLoginDto, cancellationToken);
        return NoContent();
    }

    /// <summary>Sets a new password for the patient (the patient asked the reception).</summary>
    [HttpPut("{patientId:int}/password")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ResetPassword(int patientId, ResetPatientPasswordDto resetPasswordDto, CancellationToken cancellationToken)
    {
        await patientService.ResetPasswordAsync(patientId, resetPasswordDto, cancellationToken);
        return NoContent();
    }

    /// <summary>Links the patient to a guardian (adult patient).</summary>
    [HttpPut("{patientId:int}/guardian")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PatientDetailsDto>> LinkGuardian(int patientId, LinkGuardianDto linkGuardianDto, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.LinkGuardianAsync(patientId, linkGuardianDto, cancellationToken);
        return Ok(patientFile);
    }

    /// <summary>Sets a custom notification phone, or resets it to the default.</summary>
    [HttpPut("{patientId:int}/notification-phone")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientDetailsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PatientDetailsDto>> UpdateNotificationPhone(int patientId, UpdateNotificationPhoneDto updateNotificationPhoneDto, CancellationToken cancellationToken)
    {
        var patientFile = await patientService.UpdateNotificationPhoneAsync(patientId, updateNotificationPhoneDto, cancellationToken);
        return Ok(patientFile);
    }
}

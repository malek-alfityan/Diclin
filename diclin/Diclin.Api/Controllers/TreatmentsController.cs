using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Treatments;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Visits (medical records): what the dentist found and did in each visit, and the services billed.
/// Base URL: /api/v1/treatments
///
/// Endpoints:
///   GET  /                  (Staff)      paged visits; ?patientId=&amp;dentistId=&amp;treatmentPlanId=&amp;fromDate=&amp;toDate=
///                                        &amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=  (newest first by default)
///   GET  /mine              (Patient)    own and dependents' visits, paged
///   GET  /{treatmentId}     (signed in)  one visit with its services (patients: own/dependents only)
///   POST /                  (Dentist)    record a visit → 201. Services become one invoice for the visit.
///                                        appointmentId (optional) → the appointment is marked Completed.
///   PUT  /{treatmentId}     (Dentist)    edit diagnosis, notes or plan link (the dentist who recorded it, or a head dentist)
///
/// Visits are never deleted: they are part of the medical and financial record.
/// sortBy accepts: visitDate, patientName, dentistName.
/// This controller only receives requests and returns responses; all rules are in TreatmentService.
/// </summary>
// ───── Value reference ─────
// treatmentId         = id of the visit from the URL
// treatmentSearch     = patient, dentist, plan, date range, page and sort from the query string
// paging              = page and sort for the patient's own list
// pagedTreatments     = final page of visits returned to the client
// savedTreatment      = final visit after saving, returned to the client
// createTreatmentDto  = new visit form (patient, appointment, plan, diagnosis, notes, services)
// updateTreatmentDto  = edited diagnosis, notes and plan link
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/treatments")]
[Produces("application/json")]
public class TreatmentsController(ITreatmentService treatmentService) : ControllerBase
{
    /// <summary>Paged visits for staff.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<TreatmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TreatmentDto>>> Search([FromQuery] TreatmentSearchDto treatmentSearch, CancellationToken cancellationToken)
    {
        var pagedTreatments = await treatmentService.SearchAsync(treatmentSearch, cancellationToken);
        return Ok(pagedTreatments);
    }

    /// <summary>The signed-in patient's visits (and dependents').</summary>
    [HttpGet("mine")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PagedResult<TreatmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TreatmentDto>>> GetMine([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var pagedTreatments = await treatmentService.SearchMineAsync(paging, cancellationToken);
        return Ok(pagedTreatments);
    }

    /// <summary>One visit with its services.</summary>
    [HttpGet("{treatmentId:int}")]
    [ProducesResponseType<TreatmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TreatmentDto>> Get(int treatmentId, CancellationToken cancellationToken)
    {
        var savedTreatment = await treatmentService.GetByIdAsync(treatmentId, cancellationToken);
        return Ok(savedTreatment);
    }

    /// <summary>Records a visit for the signed-in dentist.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<TreatmentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TreatmentDto>> Create(CreateTreatmentDto createTreatmentDto, CancellationToken cancellationToken)
    {
        var savedTreatment = await treatmentService.CreateAsync(createTreatmentDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { treatmentId = savedTreatment.Id }, savedTreatment);
    }

    /// <summary>Edits a visit (its dentist or a head dentist).</summary>
    [HttpPut("{treatmentId:int}")]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<TreatmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TreatmentDto>> Update(int treatmentId, UpdateTreatmentDto updateTreatmentDto, CancellationToken cancellationToken)
    {
        var savedTreatment = await treatmentService.UpdateAsync(treatmentId, updateTreatmentDto, cancellationToken);
        return Ok(savedTreatment);
    }
}

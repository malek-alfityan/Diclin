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
/// Treatment plans: proposed work for a patient with an estimated cost, followed over one or more visits.
/// Base URL: /api/v1/treatment-plans
///
/// Endpoints:
///   GET  /                    (Staff)      paged plans; ?patientId=&amp;dentistId=&amp;status=Planned|InProgress|Completed|Cancelled
///                                          &amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=  (newest first by default)
///   GET  /mine                (Patient)    own and dependents' plans, paged
///   GET  /{treatmentPlanId}   (signed in)  one plan (patients: own/dependents only)
///   POST /                    (Dentist)    create a plan → 201, status Planned
///   PUT  /{treatmentPlanId}   (Dentist)    edit + move status forward (creator or head dentist).
///                                          Planned → InProgress|Completed|Cancelled; InProgress → Completed|Cancelled.
///                                          Completed/Cancelled plans are closed (422).
///                                          Completed plans still accept follow-up visits; Cancelled ones do not.
///
/// The visits of a plan: GET /api/v1/treatments?treatmentPlanId={id}.
/// sortBy accepts: createdAt, title, status, estimatedCost.
/// This controller only receives requests and returns responses; all rules are in TreatmentPlanService.
/// </summary>
// ───── Value reference ─────
// treatmentPlanId  = id of the plan from the URL
// planSearch       = patient, dentist, status, page and sort from the query string
// paging           = page and sort for the patient's own list
// pagedPlans       = final page of plans returned to the client
// savedPlan        = final plan after saving, returned to the client
// createPlanDto    = new plan form (patient, service, title, description, estimated cost)
// updatePlanDto    = edited plan + new status
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/treatment-plans")]
[Produces("application/json")]
public class TreatmentPlansController(ITreatmentPlanService treatmentPlanService) : ControllerBase
{
    /// <summary>Paged plans for staff.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<TreatmentPlanDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TreatmentPlanDto>>> Search([FromQuery] TreatmentPlanSearchDto planSearch, CancellationToken cancellationToken)
    {
        var pagedPlans = await treatmentPlanService.SearchAsync(planSearch, cancellationToken);
        return Ok(pagedPlans);
    }

    /// <summary>The signed-in patient's plans (and dependents').</summary>
    [HttpGet("mine")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PagedResult<TreatmentPlanDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TreatmentPlanDto>>> GetMine([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var pagedPlans = await treatmentPlanService.SearchMineAsync(paging, cancellationToken);
        return Ok(pagedPlans);
    }

    /// <summary>One plan.</summary>
    [HttpGet("{treatmentPlanId:int}")]
    [ProducesResponseType<TreatmentPlanDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TreatmentPlanDto>> Get(int treatmentPlanId, CancellationToken cancellationToken)
    {
        var savedPlan = await treatmentPlanService.GetByIdAsync(treatmentPlanId, cancellationToken);
        return Ok(savedPlan);
    }

    /// <summary>Creates a plan for the signed-in dentist.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<TreatmentPlanDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TreatmentPlanDto>> Create(CreateTreatmentPlanDto createPlanDto, CancellationToken cancellationToken)
    {
        var savedPlan = await treatmentPlanService.CreateAsync(createPlanDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { treatmentPlanId = savedPlan.Id }, savedPlan);
    }

    /// <summary>Edits a plan and/or moves its status forward.</summary>
    [HttpPut("{treatmentPlanId:int}")]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<TreatmentPlanDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TreatmentPlanDto>> Update(int treatmentPlanId, UpdateTreatmentPlanDto updatePlanDto, CancellationToken cancellationToken)
    {
        var savedPlan = await treatmentPlanService.UpdateAsync(treatmentPlanId, updatePlanDto, cancellationToken);
        return Ok(savedPlan);
    }
}

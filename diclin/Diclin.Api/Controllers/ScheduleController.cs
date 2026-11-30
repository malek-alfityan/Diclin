using Diclin.Application.DTOs;
using Diclin.Application.Services.Appointments;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Public appointment schedule for visitors who are NOT signed in (read-only).
/// Base URL: /api/v1/schedule
///
/// Endpoints:
///   GET /?dentistId=&amp;fromDate=&amp;toDate=   (anonymous)  every slot of every working day, marked booked or free
///
/// Default range: the next 7 days; at most 31 days per request; past days are never shown.
/// Contains ONLY dentist names and times — never patient names or any patient data.
/// This is the only thing a visitor can do without signing in (besides login and the dentists' working hours/free slots).
/// This controller only receives requests and returns responses; all rules are in DentistScheduleService.
/// </summary>
// ───── Value reference ─────
// dentistId       = optional dentist to show (empty = all active dentists)
// fromDate/toDate = optional range (yyyy-MM-dd)
// scheduleSlots   = final list of slots (dentist, date, start, end, booked/free) returned to the visitor
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/schedule")]
[Produces("application/json")]
[AllowAnonymous]
public class ScheduleController(IDentistScheduleService dentistScheduleService) : ControllerBase
{
    /// <summary>Public schedule: booked/free slots, no patient data.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PublicScheduleSlotDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PublicScheduleSlotDto>>> Get(
        [FromQuery] int? dentistId, [FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, CancellationToken cancellationToken)
    {
        var scheduleSlots = await dentistScheduleService.GetPublicScheduleAsync(dentistId, fromDate, toDate, cancellationToken);
        return Ok(scheduleSlots);
    }
}

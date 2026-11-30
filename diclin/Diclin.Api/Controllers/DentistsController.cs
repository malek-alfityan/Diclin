using Diclin.Api.Security;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Appointments;
using Diclin.Application.Services.Staff;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Dentists list, the dentist's fixed weekly working hours, and free appointment slots.
/// Base URL: /api/v1/dentists
///
/// Endpoints:
///   GET /                                  (signed in)  active dentists (booking dropdowns, schedule filter)
///   GET /{dentistId}/working-hours         (anonymous)  weekly schedule of a dentist (days not listed = day off)
///   GET /{dentistId}/available-slots?date= (anonymous)  free slots on a date (working hours minus bookings, minus past times)
///   GET /me/working-hours                  (Dentist)    own weekly schedule
///   PUT /me/working-hours                  (Dentist)    replace own weekly schedule and slot length
///   PUT /{dentistId}/head-dentist          (Admin)      make the dentist head dentist (sees all dentists' appointments) or remove it
///
/// Working hours are set by each dentist and stay fixed until the dentist changes them.
/// Anonymous endpoints show only times and dentist names, never patient data.
/// This controller only receives requests and returns responses; rules are in DentistScheduleService and StaffService.
/// </summary>
// ───── Value reference ─────
// dentistId           = id of the dentist from the URL
// date                = day to look up free slots for (yyyy-MM-dd)
// activeDentists      = final list of dentists returned to the client
// dentistSchedule     = final weekly schedule returned to the client
// freeSlots           = final list of free slots returned to the client
// setWorkingHoursDto  = the dentist's full weekly schedule + slot length to save
// setHeadDentistDto   = true = make head dentist, false = remove
// staffAccount        = final dentist account (with IsHeadDentist) returned to the admin
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/dentists")]
[Produces("application/json")]
public class DentistsController(IDentistScheduleService dentistScheduleService, IStaffService staffService) : ControllerBase
{
    /// <summary>Active dentists.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DentistDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DentistDto>>> List(CancellationToken cancellationToken)
    {
        var activeDentists = await dentistScheduleService.ListDentistsAsync(cancellationToken);
        return Ok(activeDentists);
    }

    /// <summary>A dentist's weekly working hours.</summary>
    [HttpGet("{dentistId:int}/working-hours")]
    [AllowAnonymous]
    [ProducesResponseType<DentistScheduleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DentistScheduleDto>> GetWorkingHours(int dentistId, CancellationToken cancellationToken)
    {
        var dentistSchedule = await dentistScheduleService.GetScheduleAsync(dentistId, cancellationToken);
        return Ok(dentistSchedule);
    }

    /// <summary>Free slots of a dentist on a date.</summary>
    [HttpGet("{dentistId:int}/available-slots")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<AvailableSlotDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AvailableSlotDto>>> GetAvailableSlots(int dentistId, [FromQuery] DateOnly date, CancellationToken cancellationToken)
    {
        var freeSlots = await dentistScheduleService.GetAvailableSlotsAsync(dentistId, date, cancellationToken);
        return Ok(freeSlots);
    }

    /// <summary>The signed-in dentist's weekly working hours.</summary>
    [HttpGet("me/working-hours")]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<DentistScheduleDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DentistScheduleDto>> GetMyWorkingHours(CancellationToken cancellationToken)
    {
        var dentistSchedule = await dentistScheduleService.GetMyScheduleAsync(cancellationToken);
        return Ok(dentistSchedule);
    }

    /// <summary>Replaces the signed-in dentist's weekly working hours.</summary>
    [HttpPut("me/working-hours")]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<DentistScheduleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DentistScheduleDto>> SetMyWorkingHours(SetWorkingHoursDto setWorkingHoursDto, CancellationToken cancellationToken)
    {
        var dentistSchedule = await dentistScheduleService.SetMyScheduleAsync(setWorkingHoursDto, cancellationToken);
        return Ok(dentistSchedule);
    }

    /// <summary>Makes the dentist head dentist, or removes it (Admin).</summary>
    [HttpPut("{dentistId:int}/head-dentist")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<StaffUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StaffUserDto>> SetHeadDentist(int dentistId, SetHeadDentistDto setHeadDentistDto, CancellationToken cancellationToken)
    {
        var staffAccount = await staffService.SetHeadDentistAsync(dentistId, setHeadDentistDto, cancellationToken);
        return Ok(staffAccount);
    }
}

using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Appointments;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Appointments: today's list, the paged schedule, booking and the status workflow.
/// Base URL: /api/v1/appointments
///
/// Endpoints:
///   GET  /today?dentistId=          (Staff)          today's FULL list, not paged, first → last appointment
///   GET  /                          (Staff)          paged schedule: ?period=Daily|Weekly|Monthly or ?fromDate=&amp;toDate=,
///                                                     &amp;dentistId=&amp;patientId=&amp;status=&amp;patientName=&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=
///   GET  /mine                      (Patient)        own and dependents' appointments, same filters
///   GET  /{appointmentId}           (signed in)      one appointment, if the caller may see it
///   POST /requests                  (Patient)        request a booking → Pending; patientId empty = myself, or a dependent's id
///   POST /                          (Staff)          book directly → Approved (or Pending)
///   PUT  /{appointmentId}           (Staff)          move/edit a Pending or Approved appointment
///   POST /{appointmentId}/status    (signed in)      approve / reject / cancel / complete
///                                                     (patients: cancel only, reason required, confirmed ones 24 h before)
///
/// Who sees what: a dentist sees own appointments only; the head dentist, secretary and admin see all dentists
/// and may pick one with dentistId. A dentist never gets two overlapping appointments (409), and nothing can be
/// booked outside working hours (422), whoever books it. sortBy accepts: date (default), patientName, dentistName, status, createdAt.
/// Weeks start on Saturday (BookingRules.WeekStartDay).
/// This controller only receives requests and returns responses; all rules are in AppointmentService.
/// </summary>
// ───── Value reference ─────
// appointmentId          = id of the appointment from the URL
// dentistId              = optional dentist to show (ignored/forbidden for a normal dentist asking for someone else)
// appointmentFilter      = period or date range, dentist, patient, status, page and sort from the query string
// todayAppointments      = final unpaged list for today returned to the client
// pagedAppointments      = final page of appointments returned to the client
// savedAppointment       = final appointment after saving, returned to the client
// requestAppointmentDto  = patient's booking request (dentist, date, start time, reason)
// createAppointmentDto   = staff booking (patient, dentist, date, start/end, status)
// updateAppointmentDto   = new dentist/date/time/reason
// changeStatusDto        = new status + reason (reason required to reject)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/appointments")]
[Produces("application/json")]
public class AppointmentsController(IAppointmentService appointmentService) : ControllerBase
{
    /// <summary>Today's appointments, not paged, ordered by start time.</summary>
    [HttpGet("today")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<IReadOnlyList<AppointmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AppointmentDto>>> GetToday([FromQuery] int? dentistId, CancellationToken cancellationToken)
    {
        var todayAppointments = await appointmentService.GetTodayAsync(dentistId, cancellationToken);
        return Ok(todayAppointments);
    }

    /// <summary>Paged schedule (this week, this month, or a date range).</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<AppointmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AppointmentDto>>> Search([FromQuery] AppointmentFilterDto appointmentFilter, CancellationToken cancellationToken)
    {
        var pagedAppointments = await appointmentService.SearchAsync(appointmentFilter, cancellationToken);
        return Ok(pagedAppointments);
    }

    /// <summary>The signed-in patient's appointments (and dependents').</summary>
    [HttpGet("mine")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PagedResult<AppointmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AppointmentDto>>> GetMine([FromQuery] AppointmentFilterDto appointmentFilter, CancellationToken cancellationToken)
    {
        var pagedAppointments = await appointmentService.GetMyAppointmentsAsync(appointmentFilter, cancellationToken);
        return Ok(pagedAppointments);
    }

    /// <summary>One appointment.</summary>
    [HttpGet("{appointmentId:int}")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AppointmentDto>> GetById(int appointmentId, CancellationToken cancellationToken)
    {
        var savedAppointment = await appointmentService.GetByIdAsync(appointmentId, cancellationToken);
        return Ok(savedAppointment);
    }

    /// <summary>Patient requests an appointment (Pending until staff approve it).</summary>
    [HttpPost("requests")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AppointmentDto>> RequestAppointment(RequestAppointmentDto requestAppointmentDto, CancellationToken cancellationToken)
    {
        var savedAppointment = await appointmentService.RequestAsync(requestAppointmentDto, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { appointmentId = savedAppointment.Id }, savedAppointment);
    }

    /// <summary>Staff books an appointment directly.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AppointmentDto>> Create(CreateAppointmentDto createAppointmentDto, CancellationToken cancellationToken)
    {
        var savedAppointment = await appointmentService.CreateAsync(createAppointmentDto, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { appointmentId = savedAppointment.Id }, savedAppointment);
    }

    /// <summary>Moves or edits a Pending/Approved appointment.</summary>
    [HttpPut("{appointmentId:int}")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AppointmentDto>> Update(int appointmentId, UpdateAppointmentDto updateAppointmentDto, CancellationToken cancellationToken)
    {
        var savedAppointment = await appointmentService.UpdateAsync(appointmentId, updateAppointmentDto, cancellationToken);
        return Ok(savedAppointment);
    }

    /// <summary>Approve, reject, cancel or complete.</summary>
    [HttpPost("{appointmentId:int}/status")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AppointmentDto>> ChangeStatus(int appointmentId, ChangeAppointmentStatusDto changeStatusDto, CancellationToken cancellationToken)
    {
        var savedAppointment = await appointmentService.ChangeStatusAsync(appointmentId, changeStatusDto, cancellationToken);
        return Ok(savedAppointment);
    }
}

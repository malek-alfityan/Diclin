using Diclin.Api.Security;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Queue;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Today's waiting queue (per dentist, no ticket numbers: patients see "N people ahead of you").
/// Base URL: /api/v1/queue
///
/// Endpoints:
///   GET  /board?dentistId=                 (Staff)    SECRETARY HOME PAGE: ONE list of today's patients with the dentist's name
///                                                     on each row (in queue order), arrivals to confirm, appointments not arrived
///                                                     yet, finished patients with their invoice, rooms. dentistId = optional filter.
///                                                     A dentist gets only own patients (head dentist: all).
///   GET  /me                               (Patient)  own and dependents' status today: people ahead, estimated wait, room
///   POST /arrival                          (Patient)  "I've arrived" (30 min before → 15 min after) → waits for the secretary
///   POST /check-in                         (Staff)    secretary checks a patient in: appointment (forgot to press / no phone)
///                                                     or walk-in / emergency with a chosen place (placeAfterTicketId or plannedTime)
///   POST /tickets/{ticketId}/confirm       (Staff)    ✓ the patient is really here → takes their place in the queue
///   POST /tickets/{ticketId}/leave         (Staff)    ✗ / apologised / removed, reason required (cancelAppointment=true by default)
///   PUT  /tickets/{ticketId}/position      (Staff)    move a waiting patient (placeAfterTicketId or plannedTime);
///                                                     a patient WITH an appointment needs a reason (emergency) — saved with who/when
///   POST /tickets/{ticketId}/call          (Staff)    call to an available room (room → Occupied)
///   POST /tickets/{ticketId}/start         (Staff)    the patient is with the dentist
///   POST /tickets/{ticketId}/done          (Staff)    "Done": room → Sterilizing, appointment → Completed, reply has today's invoice
///   POST /tickets/{ticketId}/requeue       (Staff)    called but did not come in → back to waiting, room freed
///   PUT  /tickets/{ticketId}/estimate      (Dentist)  how long this case will take (changes everyone's wait after it)
///   POST /delay-notice                     (Staff)    "dentist running late" message to waiting and later patients today
///
/// Order: appointment time (on time or up to 15 min late), otherwise arrival time; walk-ins where the staff place them.
/// Pages refresh after each action or with a refresh button (no automatic polling, no public screen).
/// This controller only receives requests and returns responses; all rules are in QueueService.
/// </summary>
// ───── Value reference ─────
// ticketId            = id of the queue ticket from the URL
// dentistId           = optional dentist filter for the board
// queueBoard          = final secretary home page data returned to the client
// myStatuses          = final queue status of the patient and dependents
// savedTicket         = final ticket (with people ahead / wait / invoice) after the action
// arrivalRequestDto   = appointment the patient arrived for
// checkInDto          = reception check-in (patient, appointment or dentist, place, estimate)
// moveTicketDto       = new place (after a ticket, or a time) + reason (required for booked patients)
// callTicketDto       = room to call the patient to
// leaveQueueDto       = reason + whether to cancel the appointment
// setEstimateDto      = minutes the dentist expects for the case
// delayNoticeDto      = dentist, minutes late, optional message
// delayNoticeResult   = how many patients got the message
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/queue")]
[Produces("application/json")]
public class QueueController(IQueueService queueService) : ControllerBase
{
    /// <summary>Secretary home page: today's queue of all dentists.</summary>
    [HttpGet("board")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueBoardDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<QueueBoardDto>> GetBoard([FromQuery] int? dentistId, CancellationToken cancellationToken)
    {
        var queueBoard = await queueService.GetBoardAsync(dentistId, cancellationToken);
        return Ok(queueBoard);
    }

    /// <summary>The signed-in patient's queue status today (and dependents').</summary>
    [HttpGet("me")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<IReadOnlyList<MyQueueStatusDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MyQueueStatusDto>>> GetMine(CancellationToken cancellationToken)
    {
        var myStatuses = await queueService.GetMyStatusAsync(cancellationToken);
        return Ok(myStatuses);
    }

    /// <summary>"I've arrived" (waits for the secretary's confirmation).</summary>
    [HttpPost("arrival")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<IReadOnlyList<MyQueueStatusDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IReadOnlyList<MyQueueStatusDto>>> RequestArrival(ArrivalRequestDto arrivalRequestDto, CancellationToken cancellationToken)
    {
        var myStatuses = await queueService.RequestArrivalAsync(arrivalRequestDto, cancellationToken);
        return Ok(myStatuses);
    }

    /// <summary>Secretary checks a patient in directly.</summary>
    [HttpPost("check-in")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> CheckIn(ReceptionCheckInDto checkInDto, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.ReceptionCheckInAsync(checkInDto, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>✓ Confirms an "I've arrived".</summary>
    [HttpPost("tickets/{ticketId:int}/confirm")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<QueueTicketDto>> Confirm(int ticketId, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.ConfirmArrivalAsync(ticketId, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>Removes a patient from the queue (✗, apologised, went home).</summary>
    [HttpPost("tickets/{ticketId:int}/leave")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> Leave(int ticketId, LeaveQueueDto leaveQueueDto, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.LeaveAsync(ticketId, leaveQueueDto, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>Moves a waiting patient (booked patients only with a reason).</summary>
    [HttpPut("tickets/{ticketId:int}/position")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> Move(int ticketId, MoveTicketDto moveTicketDto, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.MoveAsync(ticketId, moveTicketDto, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>Calls the patient to a room.</summary>
    [HttpPost("tickets/{ticketId:int}/call")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> Call(int ticketId, CallTicketDto callTicketDto, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.CallAsync(ticketId, callTicketDto, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>The patient is with the dentist.</summary>
    [HttpPost("tickets/{ticketId:int}/start")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> Start(int ticketId, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.StartAsync(ticketId, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>"Done" (secretary or dentist).</summary>
    [HttpPost("tickets/{ticketId:int}/done")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> Done(int ticketId, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.DoneAsync(ticketId, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>Called patient did not come in: back to waiting.</summary>
    [HttpPost("tickets/{ticketId:int}/requeue")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QueueTicketDto>> Requeue(int ticketId, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.RequeueAsync(ticketId, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>Dentist sets the expected length of the case.</summary>
    [HttpPut("tickets/{ticketId:int}/estimate")]
    [Authorize(Policy = AuthorizationPolicies.DentistOnly)]
    [ProducesResponseType<QueueTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<QueueTicketDto>> SetEstimate(int ticketId, SetEstimateDto setEstimateDto, CancellationToken cancellationToken)
    {
        var savedTicket = await queueService.SetEstimateAsync(ticketId, setEstimateDto, cancellationToken);
        return Ok(savedTicket);
    }

    /// <summary>"Dentist running late" message.</summary>
    [HttpPost("delay-notice")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<DelayNoticeResultDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DelayNoticeResultDto>> DelayNotice(DelayNoticeDto delayNoticeDto, CancellationToken cancellationToken)
    {
        var delayNoticeResult = await queueService.DelayNoticeAsync(delayNoticeDto, cancellationToken);
        return Ok(delayNoticeResult);
    }
}

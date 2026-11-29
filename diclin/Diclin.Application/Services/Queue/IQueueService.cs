using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Queue;

/// <summary>
/// Today's waiting queue. Implemented by QueueService.
/// Used by: QueueController (Diclin.Api), later the Secretary home page in the MVC area.
/// </summary>
public interface IQueueService
{
    /// <summary>Secretary home page: one list of all patients (dentist name on each row), arrivals to confirm,
    /// not-arrived appointments, finished patients, rooms. <paramref name="dentistId"/> = optional filter.</summary>
    Task<QueueBoardDto> GetBoardAsync(int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>Patient presses "I've arrived" (own or dependent's appointment) → waits for the secretary's confirmation.</summary>
    Task<IReadOnlyList<MyQueueStatusDto>> RequestArrivalAsync(ArrivalRequestDto arrivalRequestDto, CancellationToken cancellationToken = default);

    /// <summary>Secretary confirms an arrival (✓): the patient takes their place in the queue.</summary>
    Task<QueueTicketDto> ConfirmArrivalAsync(int ticketId, CancellationToken cancellationToken = default);

    /// <summary>Secretary checks a patient in directly (appointment, walk-in or emergency).</summary>
    Task<QueueTicketDto> ReceptionCheckInAsync(ReceptionCheckInDto checkInDto, CancellationToken cancellationToken = default);

    /// <summary>Moves a waiting patient to another place (booked patients only with a reason, e.g. an emergency).</summary>
    Task<QueueTicketDto> MoveAsync(int ticketId, MoveTicketDto moveTicketDto, CancellationToken cancellationToken = default);

    /// <summary>Calls a waiting patient to an available room (room → Occupied).</summary>
    Task<QueueTicketDto> CallAsync(int ticketId, CallTicketDto callTicketDto, CancellationToken cancellationToken = default);

    /// <summary>The called patient is now with the dentist.</summary>
    Task<QueueTicketDto> StartAsync(int ticketId, CancellationToken cancellationToken = default);

    /// <summary>"Done": patient leaves the queue, room → Sterilizing, appointment → Completed; reply carries today's invoice.</summary>
    Task<QueueTicketDto> DoneAsync(int ticketId, CancellationToken cancellationToken = default);

    /// <summary>A called patient did not come in: back to waiting, room freed.</summary>
    Task<QueueTicketDto> RequeueAsync(int ticketId, CancellationToken cancellationToken = default);

    /// <summary>Removes a patient from the queue with a reason (apologised → appointment cancelled; ✗ on an arrival).</summary>
    Task<QueueTicketDto> LeaveAsync(int ticketId, LeaveQueueDto leaveQueueDto, CancellationToken cancellationToken = default);

    /// <summary>Dentist sets how long this case will take.</summary>
    Task<QueueTicketDto> SetEstimateAsync(int ticketId, SetEstimateDto setEstimateDto, CancellationToken cancellationToken = default);

    /// <summary>"Dentist running late" message to waiting and later patients of today.</summary>
    Task<DelayNoticeResultDto> DelayNoticeAsync(DelayNoticeDto delayNoticeDto, CancellationToken cancellationToken = default);

    /// <summary>The signed-in patient's (and dependents') queue status for today.</summary>
    Task<IReadOnlyList<MyQueueStatusDto>> GetMyStatusAsync(CancellationToken cancellationToken = default);
}

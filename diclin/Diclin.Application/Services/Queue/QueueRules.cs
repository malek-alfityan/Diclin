using Diclin.Domain.Entities;
using Diclin.Domain.Enums;

namespace Diclin.Application.Services.Queue;

/// <summary>
/// Every number and ordering rule of the waiting queue in one place (decided with the clinic owner).
/// Used by: QueueService.
/// </summary>
// ───── Value reference ─────
// appointmentStartUtc = start of the patient's appointment (UTC)
// arrivalUtc          = moment the arrival was confirmed / the secretary checked the patient in (UTC)
// inRoomRemaining     = minutes left of the patient(s) now in the dentist's room
public static class QueueRules
{
    /// <summary>"I've arrived" opens 30 minutes before the appointment...</summary>
    public static readonly TimeSpan ArrivalWindowBefore = TimeSpan.FromMinutes(30);

    /// <summary>...and closes 15 minutes after it starts (later: ask the reception).</summary>
    public static readonly TimeSpan ArrivalWindowAfter = TimeSpan.FromMinutes(15);

    /// <summary>Arriving up to 15 minutes late keeps the appointment's place; later arrivals queue by arrival time.</summary>
    public static readonly TimeSpan LateArrivalGrace = TimeSpan.FromMinutes(15);

    /// <summary>Tickets still in the queue today (not finished, not left).</summary>
    public static readonly QueueTicketStatus[] ActiveStatuses =
        [QueueTicketStatus.PendingConfirmation, QueueTicketStatus.Waiting, QueueTicketStatus.Called, QueueTicketStatus.InService];

    /// <summary>
    /// Queue place of a patient with an appointment: the appointment time when they arrived on time (or up to 15 minutes late),
    /// otherwise the arrival time. So a dentist running late never changes the order, and a very late patient loses their place.
    /// </summary>
    public static DateTime PriorityFor(DateTime appointmentStartUtc, DateTime arrivalUtc)
        => arrivalUtc <= appointmentStartUtc + LateArrivalGrace ? appointmentStartUtc : arrivalUtc;

    /// <summary>
    /// Queue order (of one dentist, or of all dentists for the board): patients in a room first (by call time),
    /// then waiting patients by PriorityTime, then confirmation time.
    /// </summary>
    public static List<QueueTicket> OrderLine(IEnumerable<QueueTicket> dentistTickets)
    {
        var activeTickets = dentistTickets.Where(t => t.Status is QueueTicketStatus.Called or QueueTicketStatus.InService or QueueTicketStatus.Waiting).ToList();
        return activeTickets.Where(t => t.Status != QueueTicketStatus.Waiting).OrderBy(t => t.CalledAt)
            .Concat(activeTickets.Where(t => t.Status == QueueTicketStatus.Waiting)
                .OrderBy(t => t.PriorityTime).ThenBy(t => t.CheckedInAt).ThenBy(t => t.Id))
            .ToList();
    }

    /// <summary>
    /// People ahead and estimated wait for every WAITING ticket of one dentist.
    /// Wait = what is left of the case(s) in the room (dentist's estimate − time already spent, never below 0)
    ///      + the estimated length of every waiting case before this one.
    /// </summary>
    public static Dictionary<int, (int PeopleAhead, int EstimatedWaitMinutes)> Positions(IReadOnlyList<QueueTicket> orderedLine, DateTime nowUtc)
    {
        var inRoomRemaining = orderedLine
            .Where(t => t.Status is QueueTicketStatus.Called or QueueTicketStatus.InService)
            .Sum(t => Math.Max(0, t.EstimatedMinutes - (int)(nowUtc - (t.CalledAt ?? nowUtc)).TotalMinutes));

        var positions = new Dictionary<int, (int, int)>();
        var peopleAhead = 0;
        var waitMinutes = inRoomRemaining;
        foreach (var waitingTicket in orderedLine.Where(t => t.Status == QueueTicketStatus.Waiting))
        {
            positions[waitingTicket.Id] = (peopleAhead, waitMinutes);
            peopleAhead++;
            waitMinutes += waitingTicket.EstimatedMinutes;
        }
        return positions;
    }
}

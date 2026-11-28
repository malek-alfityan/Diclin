using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// A patient's place in today's queue. Created only when the patient checks in (activates their turn):
/// "I've arrived" button, scanning the reception QR code, or check-in by the secretary.
/// No number is shown; the patient sees how many people are ahead of them with the same dentist:
/// count of Waiting tickets in the same queue and dentist with an earlier CheckedInAt.
/// Used by: Patient (checks in, sees people ahead), Secretary (checks in walk-ins, calls to room), Dentist (in service/done).
/// Used for: "N people ahead of you", wait estimate, waiting screen counts, and which room the patient was called to.
/// </summary>
public class QueueTicket : BaseEntity
{
    public int WaitingQueueId { get; set; }
    public WaitingQueue WaitingQueue { get; set; } = null!;

    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    /// <summary>The queue is per dentist: people ahead are counted only among this dentist's patients.</summary>
    public int DentistId { get; set; }
    public Dentist Dentist { get; set; } = null!;

    /// <summary>Today's appointment being checked in (null for walk-ins added by the secretary).</summary>
    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    /// <summary>Room the patient was called to.</summary>
    public int? DentalRoomId { get; set; }
    public DentalRoom? DentalRoom { get; set; }

    public QueueTicketStatus Status { get; set; } = QueueTicketStatus.Waiting;

    public CheckInMethod CheckInMethod { get; set; }

    /// <summary>Moment the turn was activated; defines the order in the queue.</summary>
    public DateTime CheckedInAt { get; set; } = DateTime.UtcNow;
    public DateTime? CalledAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

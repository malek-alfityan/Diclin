using System.ComponentModel.DataAnnotations;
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

    /// <summary>Moment the patient pressed "I've arrived" (null when the secretary checked them in directly).</summary>
    public DateTime? ArrivalRequestedAt { get; set; }

    /// <summary>Moment the arrival was confirmed (the patient is really at the clinic). Null while PendingConfirmation.</summary>
    public DateTime? CheckedInAt { get; set; }

    /// <summary>Secretary/staff member who confirmed the arrival or checked the patient in.</summary>
    public int? CheckedInByUserId { get; set; }
    public User? CheckedInByUser { get; set; }

    /// <summary>
    /// Order key of the queue (UTC): appointment start time when the patient arrived on time (up to 15 minutes late),
    /// otherwise the arrival time; for walk-ins and emergencies the place chosen by the secretary or dentist.
    /// </summary>
    public DateTime? PriorityTime { get; set; }

    /// <summary>Why the staff moved this patient (required for a patient with an appointment, e.g. "Emergency: severe pain").</summary>
    [MaxLength(200)]
    public string? MoveReason { get; set; }

    /// <summary>Staff member who last moved this patient, and when (audit of every change to the order).</summary>
    public int? MovedByUserId { get; set; }
    public User? MovedByUser { get; set; }
    public DateTime? MovedAt { get; set; }

    /// <summary>Expected treatment length in minutes, set by the dentist per case (default: the dentist's slot length).</summary>
    public int EstimatedMinutes { get; set; } = 30;

    /// <summary>Why the patient left the queue (apologised, arrival rejected, ...).</summary>
    [MaxLength(200)]
    public string? LeftReason { get; set; }
    public DateTime? CalledAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

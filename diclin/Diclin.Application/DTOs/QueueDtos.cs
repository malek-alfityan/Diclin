using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

// ---------- Queue (today's waiting line per dentist) ----------

/// <summary>
/// One patient in today's queue, as staff see it (names are shown to staff only).
/// Used by: Secretary, Dentist.
/// Used for: Rows of the secretary's home page (queue board) and the dentist's queue.
/// </summary>
public class QueueTicketDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public int? AppointmentId { get; set; }

    /// <summary>Appointment start time, so staff can spot early/late arrivals. Null for walk-ins/emergencies.</summary>
    public TimeOnly? AppointmentTime { get; set; }
    public int? DentalRoomId { get; set; }
    public string? DentalRoomName { get; set; }
    public QueueTicketStatus Status { get; set; }
    public CheckInMethod CheckInMethod { get; set; }

    /// <summary>Waiting patients of the same dentist placed before this one.</summary>
    public int PeopleAhead { get; set; }

    /// <summary>Minutes until this patient is expected to go in (sum of the cases before + what is left of the current one).</summary>
    public int? EstimatedWaitMinutes { get; set; }

    /// <summary>Treatment length the dentist expects for this case.</summary>
    public int EstimatedMinutes { get; set; }

    public DateTime? ArrivalRequestedAt { get; set; }
    public DateTime? CheckedInAt { get; set; }
    public DateTime? PriorityTime { get; set; }
    public DateTime? CalledAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LeftReason { get; set; }

    /// <summary>Set when the staff moved this patient: why, who (user id) and when.</summary>
    public string? MoveReason { get; set; }
    public int? MovedByUserId { get; set; }
    public DateTime? MovedAt { get; set; }

    /// <summary>Today's invoice of this patient with this dentist (filled after "Done", so the secretary can take the payment).</summary>
    public int? InvoiceId { get; set; }
    public PaymentStatus? InvoicePaymentStatus { get; set; }
    public decimal? InvoiceRemainingAmount { get; set; }
}

/// <summary>
/// The secretary's home page: ONE list of today's patients of all dentists, the dentist's name next to each patient.
/// A dentist gets only own patients (a head dentist gets all); the secretary may filter with ?dentistId=.
/// Used by: Secretary (home page), Dentist.
/// Used for: GET /api/v1/queue/board. Refreshed after every action or with the refresh button (no automatic polling).
/// </summary>
public class QueueBoardDto
{
    public DateOnly Date { get; set; }

    /// <summary>Patients who pressed "I've arrived" and wait for the secretary's ✓ / ✗ (oldest first).</summary>
    public List<QueueTicketDto> PendingConfirmations { get; set; } = new();

    /// <summary>
    /// Everyone in the queue: patients in a room first, then waiting patients by their place (PriorityTime).
    /// PeopleAhead / EstimatedWaitMinutes are counted within each patient's own dentist.
    /// </summary>
    public List<QueueTicketDto> InQueue { get; set; } = new();

    /// <summary>Today's approved appointments whose patient has not arrived yet, by start time (secretary can press "Arrived").</summary>
    public List<AppointmentDto> NotArrivedYet { get; set; } = new();

    /// <summary>Patients finished today (newest first), with their invoice so the secretary can take the payment.</summary>
    public List<QueueTicketDto> Finished { get; set; } = new();

    public List<DentalRoomDto> Rooms { get; set; } = new();
}

/// <summary>
/// Patient presses "I've arrived" for today's appointment (own or a dependent's).
/// Allowed from 30 minutes before to 15 minutes after the start. The turn becomes active only after the secretary confirms.
/// Used by: Patient.
/// Used for: Patient area → Today's appointment → "I've arrived".
/// </summary>
public class ArrivalRequestDto
{
    [Required]
    public int AppointmentId { get; set; }
}

/// <summary>
/// Secretary checks a patient in directly: a patient with an appointment who forgot to press "I've arrived",
/// or a walk-in / emergency (no appointment) placed where the staff decide.
/// Used by: Secretary, Dentist.
/// Used for: Queue board → "Arrived" / "Add walk-in".
/// </summary>
public class ReceptionCheckInDto
{
    [Required]
    public int PatientId { get; set; }

    /// <summary>Today's appointment; null for a walk-in or emergency (then DentistId is required).</summary>
    public int? AppointmentId { get; set; }

    /// <summary>Dentist for a walk-in; taken from the appointment otherwise.</summary>
    public int? DentistId { get; set; }

    /// <summary>Walk-in only: put this patient right after that ticket.</summary>
    public int? PlaceAfterTicketId { get; set; }

    /// <summary>Walk-in only: give this patient the place of this time today (e.g. 15:45). Empty + no PlaceAfterTicketId = end of the queue.</summary>
    public TimeOnly? PlannedTime { get; set; }

    /// <summary>Expected treatment length; default = the dentist's appointment length.</summary>
    [Range(5, 480)]
    public int? EstimatedMinutes { get; set; }
}

/// <summary>
/// Moves a waiting patient to another place in the queue: right after a ticket, or the place of a time today.
/// A patient WITH an appointment can be moved only with a reason (e.g. an emergency); the reason, who and when are saved.
/// Used by: Secretary, Dentist.
/// Used for: Queue board → Move.
/// </summary>
public class MoveTicketDto
{
    public int? PlaceAfterTicketId { get; set; }
    public TimeOnly? PlannedTime { get; set; }

    /// <summary>Required for a patient with an appointment; optional for walk-ins.</summary>
    [MaxLength(200)]
    public string? Reason { get; set; }
}

/// <summary>
/// Calls a waiting patient to a free treatment room.
/// Used by: Secretary, Dentist.
/// Used for: Queue board → Call.
/// </summary>
public class CallTicketDto
{
    [Required]
    public int DentalRoomId { get; set; }
}

/// <summary>
/// Removes a patient from the queue with a reason: apologised, arrival not confirmed (not at the clinic), went home.
/// Used by: Secretary, Dentist.
/// Used for: Queue board → "Apologised / remove", and ✗ on an arrival to confirm.
/// </summary>
public class LeaveQueueDto
{
    [Required, MaxLength(200)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>true (default) = the patient apologised: today's appointment is cancelled with the same reason.</summary>
    public bool CancelAppointment { get; set; } = true;
}

/// <summary>
/// Dentist sets how long this case is expected to take.
/// Used by: Dentist.
/// Used for: Queue → case length (changes everyone's estimated wait after it).
/// </summary>
public class SetEstimateDto
{
    [Range(5, 480)]
    public int EstimatedMinutes { get; set; }
}

/// <summary>
/// "The dentist is running late" message sent to the dentist's waiting patients and to later patients of today.
/// Used by: Secretary, Dentist.
/// Used for: Queue board → Notify delay.
/// </summary>
public class DelayNoticeDto
{
    [Required]
    public int DentistId { get; set; }

    [Range(5, 240)]
    public int DelayMinutes { get; set; }

    [MaxLength(300)]
    public string? Message { get; set; }
}

/// <summary>
/// How many patients got the delay message.
/// Used by: Secretary, Dentist.
/// Used for: Reply of POST /queue/delay-notice.
/// </summary>
public class DelayNoticeResultDto
{
    public int NotifiedPatients { get; set; }
}

/// <summary>
/// The signed-in patient's queue status for today (self and dependents), e.g. "2 people ahead of you".
/// Used by: Patient.
/// Used for: Patient area → My turn (refreshed by the patient, no automatic polling).
/// </summary>
public class MyQueueStatusDto
{
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int? AppointmentId { get; set; }
    public TimeOnly? AppointmentTime { get; set; }
    public string DentistName { get; set; } = string.Empty;

    /// <summary>Null = not in the queue yet (the page shows "I've arrived" when CanRequestArrival is true).</summary>
    public QueueTicketStatus? Status { get; set; }
    public bool CanRequestArrival { get; set; }

    public int PeopleAhead { get; set; }
    public int? EstimatedWaitMinutes { get; set; }

    /// <summary>Set once the patient is called: "Please go to Room 2".</summary>
    public string? RoomName { get; set; }
}

// ---------- Dental Rooms ----------

/// <summary>
/// Read model of a treatment room and its state.
/// Used by: Secretary, Dentist.
/// Used for: Rooms page and the queue board.
/// </summary>
public class DentalRoomDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public RoomStatus Status { get; set; }
    public int? CurrentDentistId { get; set; }
    public string? CurrentDentistName { get; set; }
    public DateTime StatusChangedAt { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>
/// Adds a treatment room.
/// Used by: Admin.
/// Used for: Admin area → Rooms → Create.
/// </summary>
public class CreateDentalRoomDto
{
    [Required, MaxLength(50)]
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Renames a room or takes it out of use (IsActive = false, archive).
/// Used by: Admin.
/// Used for: Admin area → Rooms → Edit.
/// </summary>
public class UpdateDentalRoomDto
{
    [Required, MaxLength(50)]
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Changes a room state by hand: Sterilizing → Available ("ready"), or Available → Sterilizing.
/// Occupied is set only by calling a patient, and freed only by "Done", "back to waiting" or "remove".
/// Used by: Secretary, Dentist.
/// Used for: Rooms → Ready / Sterilize.
/// </summary>
public class UpdateRoomStatusDto
{
    [Required]
    public RoomStatus NewStatus { get; set; }
}

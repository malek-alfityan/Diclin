using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of a queue entry, ordered by check-in time.
/// Used by: Secretary, Dentist.
/// Used for: Staff queue page (patient names are shown to staff only, never on the public screen).
/// </summary>
public class QueueTicketDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public int? AppointmentId { get; set; }
    /// <summary>Appointment start time, so staff can spot early/late arrivals.</summary>
    public TimeOnly? AppointmentTime { get; set; }
    public int? DentalRoomId { get; set; }
    public string? DentalRoomName { get; set; }
    public QueueTicketStatus Status { get; set; }
    public CheckInMethod CheckInMethod { get; set; }
    /// <summary>Waiting patients of the same dentist who checked in earlier.</summary>
    public int PeopleAhead { get; set; }
    public DateTime CheckedInAt { get; set; }
    public DateTime? CalledAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

/// <summary>
/// Patient activates their turn: by pressing "I've arrived" (QrCode empty) or by scanning
/// the reception QR code (QrCode = scanned code). Requires an approved appointment today.
/// Used by: Patient.
/// Used for: Patient area → Today's appointment → "I've arrived" / QR scan link.
/// </summary>
public class SelfCheckInDto
{
    [Required]
    public int AppointmentId { get; set; }

    /// <summary>Code read from the reception QR; must equal today's WaitingQueue.CheckInCode.</summary>
    [MaxLength(32)]
    public string? QrCode { get; set; }
}

/// <summary>
/// Secretary activates a patient's turn at the desk (patient without phone, elderly, or walk-in).
/// Used by: Secretary.
/// Used for: Secretary area → Queue → Check in.
/// </summary>
public class ReceptionCheckInDto
{
    [Required]
    public int PatientId { get; set; }

    /// <summary>Today's appointment; null for a walk-in (then DentistId is required).</summary>
    public int? AppointmentId { get; set; }

    /// <summary>Dentist for a walk-in; taken from the appointment otherwise.</summary>
    public int? DentistId { get; set; }
}

/// <summary>
/// Today's check-in QR code for the reception screen.
/// Used by: Secretary / reception display.
/// Used for: Secretary area → Queue → Show QR. CheckInUrl is encoded in the QR image.
/// </summary>
public class CheckInQrDto
{
    public DateOnly Date { get; set; }
    public string Code { get; set; } = string.Empty;
    /// <summary>Link the patient's phone opens after scanning, e.g. /Patient/Queue/CheckIn?code=...</summary>
    public string CheckInUrl { get; set; } = string.Empty;
}

/// <summary>
/// Calls a ticket to a treatment room.
/// Used by: Secretary, Dentist.
/// Used for: Queue → Call next.
/// </summary>
public class CallTicketDto
{
    [Required]
    public int TicketId { get; set; }

    [Required]
    public int DentalRoomId { get; set; }
}

/// <summary>
/// Changes a ticket state (in service, done, no-show).
/// Used by: Secretary, Dentist.
/// Used for: Queue actions.
/// </summary>
public class UpdateTicketStatusDto
{
    [Required]
    public QueueTicketStatus NewStatus { get; set; }
}

/// <summary>
/// Data for the public waiting screen: per-dentist waiting counts and room states. No names, no numbers.
/// Used by: Public waiting screen.
/// Used for: Shared controller → Queue display.
/// </summary>
public class QueueDisplayDto
{
    public List<DentistQueueSummaryDto> Dentists { get; set; } = new();
    public List<DentalRoomDto> Rooms { get; set; } = new();
}

/// <summary>
/// One dentist's line on the waiting screen: how many are waiting and which room they work in.
/// Used by: Waiting screen.
/// Used for: Inside QueueDisplayDto.
/// </summary>
public class DentistQueueSummaryDto
{
    public string DentistName { get; set; } = string.Empty;
    public string? RoomName { get; set; }
    public RoomStatus? RoomStatus { get; set; }
    public int WaitingCount { get; set; }
}

/// <summary>
/// The signed-in patient's own queue status, e.g. "2 people ahead of you".
/// Not checked in yet → IsCheckedIn = false and the page shows the "I've arrived" / scan QR options.
/// Used by: Patient.
/// Used for: Patient area → My queue (refreshes periodically).
/// </summary>
public class MyQueueStatusDto
{
    public bool IsCheckedIn { get; set; }
    public int? AppointmentId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public QueueTicketStatus? Status { get; set; }
    /// <summary>Waiting patients of the same dentist who checked in before this patient.</summary>
    public int PeopleAhead { get; set; }
    public int? EstimatedWaitMinutes { get; set; }
    /// <summary>Set once the patient is called: "Please go to Room 2".</summary>
    public string? RoomName { get; set; }
    public RoomStatus? RoomStatus { get; set; }
}

// ---------- Dental Rooms ----------

/// <summary>
/// Read model of a treatment room and its state.
/// Used by: Secretary, Dentist; patients via the waiting screen.
/// Used for: Rooms page and waiting screen.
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
/// Changes a room's state and current dentist.
/// Used by: Secretary, Dentist.
/// Used for: Rooms → Set status (e.g. Sterilizing → Available).
/// </summary>
public class UpdateRoomStatusDto
{
    [Required]
    public RoomStatus NewStatus { get; set; }

    public int? CurrentDentistId { get; set; }
}

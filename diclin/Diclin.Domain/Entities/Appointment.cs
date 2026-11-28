using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// A booked or requested appointment (spec section 9): Pending → Approved/Rejected → Completed/Cancelled.
/// Used by: Patient (requests, cancels), Secretary and Dentist (add, edit, approve, reject).
/// Used for: Clinic schedule, reminders (Notification), check-in (QueueTicket), and the visit record (Treatment).
/// </summary>
public class Appointment : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public int DentistId { get; set; }
    public Dentist Dentist { get; set; } = null!;

    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;

    /// <summary>Visit reason as entered by the patient.</summary>
    [MaxLength(500)]
    public string? Reason { get; set; }

    [MaxLength(500)]
    public string? RejectionReason { get; set; }

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Staff member who approved/rejected the appointment (secretary or dentist).</summary>
    public int? ReviewedByUserId { get; set; }
    public User? ReviewedByUser { get; set; }

    public Treatment? Treatment { get; set; }
    public QueueTicket? QueueTicket { get; set; }
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}

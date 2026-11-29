using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// A reminder or message to a patient (spec section 10): 24h and 1h reminders after approval, approval/rejection notices.
/// Used by: System (scheduled automatically), Secretary (manual messages), Patient (reads in-app).
/// Used for: SMS / in-app sending. SentToPhoneNumber keeps the number actually used, for history.
/// </summary>
public class Notification : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    public NotificationType Type { get; set; }
    public NotificationChannel Channel { get; set; } = NotificationChannel.Sms;
    public NotificationStatus Status { get; set; } = NotificationStatus.Scheduled;

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Number the SMS was sent to, copied from Patient.NotificationPhoneNumber at send time,
    /// so history stays correct after the number is changed. Null for in-app notifications.
    /// </summary>
    [MaxLength(ValidationRules.PhoneMaxLength)]
    public string? SentToPhoneNumber { get; set; }

    public DateTime ScheduledAt { get; set; }
    public DateTime? SentAt { get; set; }

    public bool IsRead { get; set; }

    /// <summary>Secretary/admin who wrote or sent it (null for automatic reminders).</summary>
    public int? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    /// <summary>How many times sending was tried (SMS retries after a failure).</summary>
    public int AttemptCount { get; set; }

    /// <summary>Last sending error or why it was stopped (e.g. "No notification phone", "Appointment already started").</summary>
    [MaxLength(300)]
    public string? LastError { get; set; }
}

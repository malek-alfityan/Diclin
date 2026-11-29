using System.ComponentModel.DataAnnotations;
using Diclin.Application.Common.Paging;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of a notification, including the number it was sent to and the sending result.
/// Used by: Secretary, Admin (all); Patient (own in-app inbox).
/// Used for: Notification list, sending history, patient inbox.
/// </summary>
public class NotificationDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int? AppointmentId { get; set; }
    public NotificationType Type { get; set; }
    public NotificationChannel Channel { get; set; }
    public NotificationStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? SentToPhoneNumber { get; set; }
    public DateTime ScheduledAt { get; set; }
    public DateTime? SentAt { get; set; }
    public bool IsRead { get; set; }
    public string? CreatedByName { get; set; }
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// Filters + paging for the notifications list (sending history). All filters are optional.
/// Used by: Secretary, Admin (GET /api/v1/notifications).
/// Used for: Messages of one patient, failed SMS, scheduled reminders, messages of a period.
/// </summary>
public class NotificationSearchDto : PagingParams
{
    public int? PatientId { get; set; }
    public NotificationType? Type { get; set; }
    public NotificationChannel? Channel { get; set; }
    public NotificationStatus? Status { get; set; }

    /// <summary>First day (clinic local date) of ScheduledAt to include.</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Last day (clinic local date) of ScheduledAt to include.</summary>
    public DateOnly? ToDate { get; set; }
}

/// <summary>
/// Manual message to a patient: in the app, by SMS, or both; now or at a chosen time.
/// Used by: Secretary, Admin.
/// Used for: Secretary area → Send message.
/// </summary>
public class CreateNotificationDto
{
    [Required]
    public int PatientId { get; set; }

    public int? AppointmentId { get; set; }

    /// <summary>InApp, Sms or both. Default: in the app only.</summary>
    [MinLength(1)]
    public List<NotificationChannel> Channels { get; set; } = [NotificationChannel.InApp];

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    /// <summary>Empty = now. A later time (UTC, at most 90 days ahead) schedules the message.</summary>
    public DateTime? ScheduledAt { get; set; }
}

/// <summary>
/// One patient who would get the check-up recall (preview before the secretary presses "Send").
/// Used by: Secretary, Admin.
/// Used for: GET /api/v1/notifications/checkup-recall (list + count).
/// </summary>
public class RecallCandidateDto
{
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string NotificationPhoneNumber { get; set; } = string.Empty;
    public DateTime LastVisitDate { get; set; }
}

/// <summary>
/// Result of the check-up recall button.
/// Used by: Secretary, Admin.
/// Used for: Reply of POST /api/v1/notifications/checkup-recall.
/// </summary>
public class RecallResultDto
{
    public int RecalledPatients { get; set; }
    public int SmsQueued { get; set; }
}

/// <summary>
/// Number of unread in-app notifications of the signed-in patient (and dependents), for the bell icon.
/// Used by: Patient.
/// Used for: GET /api/v1/notifications/mine/unread-count.
/// </summary>
public class UnreadCountDto
{
    public int UnreadCount { get; set; }
}

/// <summary>
/// Changes where a patient's SMS reminders go, without touching the login phone; can reset to default.
/// Used by: Secretary.
/// Used for: Secretary area → Patient file → Notification phone.
/// </summary>
public class UpdateNotificationPhoneDto
{
    [Required]
    public int PatientId { get; set; }

    /// <summary>New number. Ignored when ResetToDefault is true.</summary>
    [MaxLength(ValidationRules.PhoneMaxLength)]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = ValidationRules.PhoneMessage)]
    public string? NotificationPhoneNumber { get; set; }

    /// <summary>
    /// True = drop the custom number and go back to the default
    /// (adult → login phone, minor → guardian's notification phone).
    /// </summary>
    public bool ResetToDefault { get; set; }
}

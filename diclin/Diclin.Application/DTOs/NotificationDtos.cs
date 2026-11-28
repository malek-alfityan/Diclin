using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of a notification, including the number it was sent to.
/// Used by: Patient (own), Secretary.
/// Used for: Notification list and sending history.
/// </summary>
public class NotificationDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public int? AppointmentId { get; set; }
    public NotificationType Type { get; set; }
    public NotificationChannel Channel { get; set; }
    public NotificationStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? SentToPhoneNumber { get; set; }
    public DateTime ScheduledAt { get; set; }
    public DateTime? SentAt { get; set; }
    public bool IsRead { get; set; }
}

/// <summary>
/// Manual message to a patient (SMS or in-app).
/// Used by: Secretary.
/// Used for: Secretary area → Send notification.
/// </summary>
public class CreateNotificationDto
{
    [Required]
    public int PatientId { get; set; }

    public int? AppointmentId { get; set; }

    public NotificationType Type { get; set; } = NotificationType.General;

    public NotificationChannel Channel { get; set; } = NotificationChannel.InApp;

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    public DateTime? ScheduledAt { get; set; }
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

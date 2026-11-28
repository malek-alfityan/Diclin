using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Enums;

using Diclin.Application.Common.Paging;

namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of an appointment with patient and dentist names.
/// Used by: Patient (own), Secretary, Dentist.
/// Used for: Schedules, lists, dashboards and the patient file.
/// </summary>
public class AppointmentDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public AppointmentStatus Status { get; set; }
    public string? Reason { get; set; }
    public string? RejectionReason { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Patient's appointment request; always starts as Pending.
/// Used by: Patient.
/// Used for: Patient area → Request appointment.
/// </summary>
public class RequestAppointmentDto
{
    /// <summary>Empty = for myself. Otherwise the id of a dependent (minor) I am the guardian of.</summary>
    public int? PatientId { get; set; }

    [Required]
    public int DentistId { get; set; }

    [Required]
    public DateOnly Date { get; set; }

    [Required]
    public TimeOnly StartTime { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }
}

/// <summary>
/// Appointment added directly by staff; Approved by default.
/// Used by: Secretary, Dentist.
/// Used for: Secretary/Dentist area → Appointments → Create.
/// </summary>
public class CreateAppointmentDto
{
    [Required]
    public int PatientId { get; set; }

    [Required]
    public int DentistId { get; set; }

    [Required]
    public DateOnly Date { get; set; }

    [Required]
    public TimeOnly StartTime { get; set; }

    [Required]
    public TimeOnly EndTime { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Approved;
}

/// <summary>
/// Edits dentist, date or time of an appointment.
/// Used by: Secretary, Dentist.
/// Used for: Appointments → Edit.
/// </summary>
public class UpdateAppointmentDto
{
    [Required]
    public int DentistId { get; set; }

    [Required]
    public DateOnly Date { get; set; }

    [Required]
    public TimeOnly StartTime { get; set; }

    [Required]
    public TimeOnly EndTime { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }
}

/// <summary>
/// Approve / reject / cancel / complete an appointment, with optional reason.
/// Used by: Secretary and Dentist (all), Patient (cancel own).
/// Used for: Appointment actions; approval schedules the reminders.
/// </summary>
public class ChangeAppointmentStatusDto
{
    [Required]
    public AppointmentStatus NewStatus { get; set; }

    /// <summary>Rejection or cancellation reason.</summary>
    [MaxLength(500)]
    public string? Reason { get; set; }
}

/// <summary>
/// Filters for the appointment schedule (paged): period or date range, dentist, patient, status.
/// Used by: Secretary (all dentists, or one chosen dentist), Dentist (own only; a head dentist may pick any dentist).
/// Used for: This week / this month / custom range lists. Today's full list uses its own unpaged endpoint.
/// </summary>
public class AppointmentFilterDto : PagingParams
{
    public int? PatientId { get; set; }
    public int? DentistId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public AppointmentStatus? Status { get; set; }
    public string? PatientName { get; set; }

    /// <summary>Quick range: Daily = today, Weekly = this week, Monthly = this month. Ignored when FromDate/ToDate are sent.</summary>
    public DashboardPeriod? Period { get; set; }
}

/// <summary>
/// A free time slot for a dentist on a day.
/// Used by: Patient and Secretary while booking.
/// Used for: Time picker on the booking forms.
/// </summary>
public class AvailableSlotDto
{
    public int DentistId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}

/// <summary>
/// One slot on the public schedule: dentist, time and whether it is taken. Contains NO patient data.
/// Used by: Anyone, even without signing in (read-only).
/// Used for: Public schedule page so visitors can see busy/free times before booking.
/// </summary>
public class PublicScheduleSlotDto
{
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool IsBooked { get; set; }
}

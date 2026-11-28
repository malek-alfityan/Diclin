using System.ComponentModel.DataAnnotations;

namespace Diclin.Application.DTOs;

/// <summary>
/// Read model of a dentist (name, specialization, license).
/// Used by: Patient and Secretary (choose dentist), Admin (list).
/// Used for: Dentist dropdowns when booking, and dentists list.
/// </summary>
public class DentistDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Specialization { get; set; }
    public string? LicenseNumber { get; set; }
    public bool IsActive { get; set; }
    public bool IsHeadDentist { get; set; }
    public int AppointmentSlotMinutes { get; set; }
}

/// <summary>
/// Read model of a secretary.
/// Used by: Admin.
/// Used for: Secretaries list.
/// </summary>
public class SecretaryDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public DateOnly? HireDate { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>
/// Makes a dentist the head (responsible) dentist or removes that role.
/// Used by: Admin.
/// Used for: Admin area → Dentists → Head dentist toggle. A head dentist can view all dentists' appointments.
/// </summary>
public class SetHeadDentistDto
{
    public bool IsHeadDentist { get; set; }
}

/// <summary>
/// One working day in the dentist's weekly schedule.
/// Used by: Dentist (edit), Patient and Secretary (read while booking).
/// Used for: Rows inside DentistScheduleDto and SetWorkingHoursDto.
/// </summary>
public class WorkingDayDto
{
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}

/// <summary>
/// The dentist's full weekly schedule (days not listed are days off) and slot length.
/// Used by: Dentist (own), Secretary and Patient (read).
/// Used for: Dentist area → My working hours; booking forms.
/// </summary>
public class DentistScheduleDto
{
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public int AppointmentSlotMinutes { get; set; }
    public List<WorkingDayDto> WorkingDays { get; set; } = new();
}

/// <summary>
/// Replaces the dentist's whole weekly schedule in one save (fixed until the dentist changes it).
/// Used by: Dentist (own schedule only).
/// Used for: Dentist area → My working hours → Save.
/// </summary>
public class SetWorkingHoursDto
{
    [Range(10, 240)]
    public int AppointmentSlotMinutes { get; set; } = 30;

    /// <summary>At most one row per day; EndTime must be after StartTime (checked by the service).</summary>
    [MaxLength(7)]
    public List<WorkingDayDto> WorkingDays { get; set; } = new();
}

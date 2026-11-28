using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Appointments;

/// <summary>
/// Dentists list, the dentist's fixed weekly working hours, and free appointment slots.
/// Used by: DentistsController (Diclin.Api).
/// </summary>
public interface IDentistScheduleService
{
    /// <summary>Active dentists (for booking dropdowns and the schedule filter).</summary>
    Task<IReadOnlyList<DentistDto>> ListDentistsAsync(CancellationToken cancellationToken = default);

    /// <summary>A dentist's weekly schedule (days not listed are days off).</summary>
    Task<DentistScheduleDto> GetScheduleAsync(int dentistId, CancellationToken cancellationToken = default);

    /// <summary>The signed-in dentist's own schedule.</summary>
    Task<DentistScheduleDto> GetMyScheduleAsync(CancellationToken cancellationToken = default);

    /// <summary>Replaces the signed-in dentist's whole weekly schedule and slot length.</summary>
    Task<DentistScheduleDto> SetMyScheduleAsync(SetWorkingHoursDto setWorkingHoursDto, CancellationToken cancellationToken = default);

    /// <summary>Free slots of a dentist on a date, built from working hours minus booked appointments.</summary>
    Task<IReadOnlyList<AvailableSlotDto>> GetAvailableSlotsAsync(int dentistId, DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Public schedule for visitors (no sign-in): every slot of every working day, marked booked or free.
    /// Contains NO patient data. Default range: next 7 days; max 31 days.
    /// </summary>
    Task<IReadOnlyList<PublicScheduleSlotDto>> GetPublicScheduleAsync(int? dentistId, DateOnly? fromDate, DateOnly? toDate, CancellationToken cancellationToken = default);
}

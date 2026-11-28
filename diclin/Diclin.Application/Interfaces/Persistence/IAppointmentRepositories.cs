using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Dentist queries. Implemented in Infrastructure (DentistRepository).
/// Used by: DentistScheduleService, AppointmentService.
/// Used for: Dentist lists and the dentist's weekly working hours.
/// </summary>
public interface IDentistRepository : IGenericRepository<Dentist>
{
    /// <summary>Dentist with User and WorkingHours (tracked, so the schedule can be edited). Null when not found.</summary>
    Task<Dentist?> GetWithScheduleAsync(int dentistId, CancellationToken cancellationToken = default);

    /// <summary>All dentists whose account is active, with User, ordered by first name (read-only).</summary>
    Task<IReadOnlyList<Dentist>> ListActiveAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Appointment queries. Implemented in Infrastructure (AppointmentRepository).
/// Used by: AppointmentService, DentistScheduleService, PublicScheduleService.
/// Paged lists use the generic GetPagedAsync (filters are built in AppointmentService).
/// </summary>
public interface IAppointmentRepository : IGenericRepository<Appointment>
{
    /// <summary>
    /// Appointments of one day (optionally one dentist) with patient and dentist names, ordered by start time (read-only).
    /// Used for the "today" page, which is never paged.
    /// </summary>
    Task<IReadOnlyList<Appointment>> GetDayAsync(DateOnly date, int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Appointments that hold a time slot (Pending, Approved, Completed) between two dates, with dentist names (read-only).
    /// Used for free-slot calculation and the public schedule.
    /// </summary>
    Task<IReadOnlyList<Appointment>> GetBookedAsync(int? dentistId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default);

    /// <summary>Appointment with Patient(+User) and Dentist(+User), tracked for changes. Null when not found.</summary>
    Task<Appointment?> GetForUpdateAsync(int appointmentId, CancellationToken cancellationToken = default);
}

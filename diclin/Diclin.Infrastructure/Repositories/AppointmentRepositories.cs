using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Dentist queries: active dentists list and the weekly schedule.
/// Used by: DentistScheduleService and AppointmentService (through IDentistRepository).
/// </summary>
public class DentistRepository(ClinicDbContext dbContext) : GenericRepository<Dentist>(dbContext), IDentistRepository
{
    public Task<Dentist?> GetWithScheduleAsync(int dentistId, CancellationToken cancellationToken = default)
        => EntitySet
            .Include(d => d.User)
            .Include(d => d.WorkingHours)
            .FirstOrDefaultAsync(d => d.Id == dentistId, cancellationToken);

    public async Task<IReadOnlyList<Dentist>> ListActiveAsync(CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Include(d => d.User)
            .Where(d => d.User.IsActive)
            .OrderBy(d => d.User.FirstName).ThenBy(d => d.User.LastName)
            .ToListAsync(cancellationToken);
}

/// <summary>
/// Appointment queries for the day view, free slots, the public schedule and status changes.
/// Used by: AppointmentService, DentistScheduleService, PublicScheduleService (through IAppointmentRepository).
/// </summary>
public class AppointmentRepository(ClinicDbContext dbContext) : GenericRepository<Appointment>(dbContext), IAppointmentRepository
{
    public async Task<IReadOnlyList<Appointment>> GetDayAsync(DateOnly date, int? dentistId, CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Include(a => a.Patient.User)
            .Include(a => a.Dentist.User)
            .Where(a => a.Date == date && (dentistId == null || a.DentistId == dentistId))
            .OrderBy(a => a.StartTime).ThenBy(a => a.Dentist.User.FirstName)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Appointment>> GetBookedAsync(int? dentistId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Include(a => a.Dentist.User)
            .Where(a => a.Date >= fromDate && a.Date <= toDate
                && (dentistId == null || a.DentistId == dentistId)
                && a.Status != AppointmentStatus.Rejected && a.Status != AppointmentStatus.Cancelled)
            .OrderBy(a => a.Date).ThenBy(a => a.StartTime)
            .ToListAsync(cancellationToken);

    public Task<Appointment?> GetForUpdateAsync(int appointmentId, CancellationToken cancellationToken = default)
        => EntitySet
            .Include(a => a.Patient.User)
            .Include(a => a.Dentist.User)
            .Include(a => a.Notifications)
            .FirstOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);
}

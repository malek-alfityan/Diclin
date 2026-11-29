using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Queue ticket queries: one day's queue, one ticket for an action, the ticket of an appointment.
/// Used by: QueueService (through IQueueTicketRepository).
/// </summary>
public class QueueTicketRepository(ClinicDbContext dbContext) : GenericRepository<QueueTicket>(dbContext), IQueueTicketRepository
{
    public async Task<IReadOnlyList<QueueTicket>> ListDayAsync(DateOnly queueDate, int? dentistId, CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Include(t => t.Patient.User)
            .Include(t => t.Dentist.User)
            .Include(t => t.Appointment)
            .Include(t => t.DentalRoom)
            .Where(t => t.WaitingQueue.QueueDate == queueDate && (dentistId == null || t.DentistId == dentistId))
            .ToListAsync(cancellationToken);

    public Task<QueueTicket?> GetForUpdateAsync(int ticketId, CancellationToken cancellationToken = default)
        => EntitySet
            .Include(t => t.Patient.User)
            .Include(t => t.Dentist.User)
            .Include(t => t.Appointment!.Notifications)
            .Include(t => t.DentalRoom)
            .Include(t => t.WaitingQueue)
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

    public Task<QueueTicket?> GetByAppointmentAsync(int appointmentId, CancellationToken cancellationToken = default)
        => EntitySet.FirstOrDefaultAsync(t => t.AppointmentId == appointmentId, cancellationToken);
}

/// <summary>
/// Treatment room queries.
/// Used by: DentalRoomService and QueueService (through IDentalRoomRepository).
/// </summary>
public class DentalRoomRepository(ClinicDbContext dbContext) : GenericRepository<DentalRoom>(dbContext), IDentalRoomRepository
{
    public async Task<IReadOnlyList<DentalRoom>> ListWithDentistAsync(bool includeInactive, CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Include(r => r.CurrentDentist!.User)
            .Where(r => includeInactive || r.IsActive)
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);
}

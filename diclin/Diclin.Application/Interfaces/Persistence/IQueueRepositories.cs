using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Queue ticket queries. Implemented in Infrastructure (QueueTicketRepository).
/// Used by: QueueService.
/// </summary>
public interface IQueueTicketRepository : IGenericRepository<QueueTicket>
{
    /// <summary>All tickets of one day (optionally one dentist) with patient, dentist, appointment and room names (read-only).</summary>
    Task<IReadOnlyList<QueueTicket>> ListDayAsync(DateOnly queueDate, int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>Ticket with patient, dentist, appointment (+ its notifications), room and day (tracked). Null when not found.</summary>
    Task<QueueTicket?> GetForUpdateAsync(int ticketId, CancellationToken cancellationToken = default);

    /// <summary>The ticket of an appointment (tracked), or null. An appointment has at most one ticket.</summary>
    Task<QueueTicket?> GetByAppointmentAsync(int appointmentId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Treatment room queries. Implemented in Infrastructure (DentalRoomRepository).
/// Used by: DentalRoomService, QueueService.
/// </summary>
public interface IDentalRoomRepository : IGenericRepository<DentalRoom>
{
    /// <summary>Rooms with their current dentist's name, ordered by name (read-only).</summary>
    Task<IReadOnlyList<DentalRoom>> ListWithDentistAsync(bool includeInactive, CancellationToken cancellationToken = default);
}

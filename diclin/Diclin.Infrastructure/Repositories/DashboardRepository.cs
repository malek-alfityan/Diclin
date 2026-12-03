using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Dashboard numbers counted and summed in SQL Server (GROUP BY / SUM / COUNT), read-only.
/// Used by: DashboardService (through IDashboardRepository).
/// </summary>
// ───── Value reference ─────
// statusCounts   = number of appointments per status in the period
// paymentRows    = sum and count of payments per method and sign (payment / refund)
public class DashboardRepository(ClinicDbContext dbContext) : IDashboardRepository
{
    public async Task<AppointmentCountsDto> GetAppointmentCountsAsync(DateOnly fromDate, DateOnly toDate, int? dentistId, CancellationToken cancellationToken = default)
    {
        var statusCounts = await dbContext.Set<Appointment>()
            .AsNoTracking()
            .Where(a => a.Date >= fromDate && a.Date <= toDate && (dentistId == null || a.DentistId == dentistId))
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(AppointmentStatus status) => statusCounts.FirstOrDefault(c => c.Status == status)?.Count ?? 0;
        return new AppointmentCountsDto
        {
            Total = statusCounts.Sum(c => c.Count),
            Approved = CountOf(AppointmentStatus.Approved),
            Completed = CountOf(AppointmentStatus.Completed),
            Cancelled = CountOf(AppointmentStatus.Cancelled),
            Rejected = CountOf(AppointmentStatus.Rejected)
        };
    }

    public async Task<ClinicNowDto> GetClinicNowAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        var ticketCounts = await dbContext.Set<QueueTicket>()
            .AsNoTracking()
            .Where(t => t.WaitingQueue.QueueDate == today)
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var roomCounts = await dbContext.Set<DentalRoom>()
            .AsNoTracking()
            .Where(r => r.IsActive)
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int Tickets(params QueueTicketStatus[] statuses) => ticketCounts.Where(c => statuses.Contains(c.Status)).Sum(c => c.Count);
        int Rooms(RoomStatus status) => roomCounts.FirstOrDefault(c => c.Status == status)?.Count ?? 0;
        return new ClinicNowDto
        {
            WaitingPatients = Tickets(QueueTicketStatus.Waiting),
            ArrivalsToConfirm = Tickets(QueueTicketStatus.PendingConfirmation),
            PatientsInRooms = Tickets(QueueTicketStatus.Called, QueueTicketStatus.InService),
            RoomsAvailable = Rooms(RoomStatus.Available),
            RoomsOccupied = Rooms(RoomStatus.Occupied),
            RoomsSterilizing = Rooms(RoomStatus.Sterilizing)
        };
    }

    public async Task<CashBoxDto> GetCashBoxAsync(DateTime fromUtc, DateTime beforeUtc, CancellationToken cancellationToken = default)
    {
        var paymentRows = await dbContext.Set<PatientPayment>()
            .AsNoTracking()
            .Where(p => p.PaidAt >= fromUtc && p.PaidAt < beforeUtc)
            .GroupBy(p => new { p.PaymentMethod, IsRefund = p.Amount < 0 })
            .Select(g => new { g.Key.PaymentMethod, g.Key.IsRefund, Amount = g.Sum(p => p.Amount), Count = g.Count() })
            .ToListAsync(cancellationToken);

        var collected = paymentRows.Where(r => !r.IsRefund).Sum(r => r.Amount);
        var refunded = -paymentRows.Where(r => r.IsRefund).Sum(r => r.Amount);
        return new CashBoxDto
        {
            Collected = collected,
            Refunded = refunded,
            Net = collected - refunded,
            PaymentCount = paymentRows.Where(r => !r.IsRefund).Sum(r => r.Count),
            ByMethod = paymentRows.GroupBy(r => r.PaymentMethod)
                .Select(g => new CashByMethodDto { PaymentMethod = g.Key, Amount = g.Sum(r => r.Amount) })
                .OrderBy(m => m.PaymentMethod).ToList()
        };
    }

    public async Task<decimal> GetBilledAsync(DateTime fromUtc, DateTime beforeUtc, int? dentistId, CancellationToken cancellationToken = default)
        => await dbContext.Set<PatientInvoice>()
            .AsNoTracking()
            .Where(i => i.IssueDate >= fromUtc && i.IssueDate < beforeUtc && (dentistId == null || i.DentistId == dentistId))
            .SumAsync(i => (decimal?)i.TotalAmount, cancellationToken) ?? 0;

    public async Task<decimal> GetCollectedAsync(DateTime fromUtc, DateTime beforeUtc, int dentistId, CancellationToken cancellationToken = default)
        => await dbContext.Set<PatientPayment>()
            .AsNoTracking()
            .Where(p => p.PaidAt >= fromUtc && p.PaidAt < beforeUtc && p.PatientInvoice.DentistId == dentistId)
            .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0;

    public async Task<decimal> GetOutstandingAsync(int? dentistId, CancellationToken cancellationToken = default)
        => await dbContext.Set<PatientInvoice>()
            .AsNoTracking()
            .Where(i => i.PaidAmount < i.TotalAmount && (dentistId == null || i.DentistId == dentistId))
            .SumAsync(i => (decimal?)(i.TotalAmount - i.PaidAmount), cancellationToken) ?? 0;

    public async Task<IReadOnlyList<DentistPerformanceDto>> GetDentistPerformanceAsync(DateOnly fromDate, DateOnly toDate, DateTime fromUtc, DateTime beforeUtc,
        bool includeMoney, CancellationToken cancellationToken = default)
        => await dbContext.Set<Dentist>()
            .AsNoTracking()
            .Where(d => d.User.IsActive)
            .OrderBy(d => d.User.FirstName).ThenBy(d => d.User.LastName)
            .Select(d => new DentistPerformanceDto
            {
                DentistId = d.Id,
                DentistName = d.User.FirstName + " " + d.User.LastName,
                CompletedAppointments = d.Appointments.Count(a => a.Date >= fromDate && a.Date <= toDate && a.Status == AppointmentStatus.Completed),
                Visits = d.Treatments.Count(t => t.VisitDate >= fromUtc && t.VisitDate < beforeUtc),
                BilledAmount = includeMoney
                    ? dbContext.Set<PatientInvoice>().Where(i => i.DentistId == d.Id && i.IssueDate >= fromUtc && i.IssueDate < beforeUtc)
                        .Sum(i => (decimal?)i.TotalAmount) ?? 0
                    : null
            })
            .ToListAsync(cancellationToken);

    public async Task<(int Visits, int DistinctPatients)> GetVisitCountsAsync(int dentistId, DateTime fromUtc, DateTime beforeUtc, CancellationToken cancellationToken = default)
    {
        var visitsQuery = dbContext.Set<Treatment>()
            .AsNoTracking()
            .Where(t => t.DentistId == dentistId && t.VisitDate >= fromUtc && t.VisitDate < beforeUtc);
        var visits = await visitsQuery.CountAsync(cancellationToken);
        var distinctPatients = await visitsQuery.Select(t => t.PatientId).Distinct().CountAsync(cancellationToken);
        return (visits, distinctPatients);
    }
}

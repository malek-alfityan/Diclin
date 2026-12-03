using Diclin.Application.DTOs;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Dashboard numbers, all counted and summed in SQL (no rows are loaded just to be counted).
/// Implemented in Infrastructure (DashboardRepository).
/// Used by: DashboardService.
/// Ranges: appointments use clinic local dates; visits, invoices and payments use UTC moments [fromUtc, beforeUtc).
/// </summary>
public interface IDashboardRepository
{
    /// <summary>Appointments of the period by status (optionally one dentist).</summary>
    Task<AppointmentCountsDto> GetAppointmentCountsAsync(DateOnly fromDate, DateOnly toDate, int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>Queue and rooms right now (today's queue).</summary>
    Task<ClinicNowDto> GetClinicNowAsync(DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>Payments received in the range, by method; refunds (negative payments) apart.</summary>
    Task<CashBoxDto> GetCashBoxAsync(DateTime fromUtc, DateTime beforeUtc, CancellationToken cancellationToken = default);

    /// <summary>Total of invoices issued in the range (optionally of one dentist).</summary>
    Task<decimal> GetBilledAsync(DateTime fromUtc, DateTime beforeUtc, int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>Net money received in the range (payments − refunds) on the invoices of one dentist.</summary>
    Task<decimal> GetCollectedAsync(DateTime fromUtc, DateTime beforeUtc, int dentistId, CancellationToken cancellationToken = default);

    /// <summary>Everything still owed on all invoices (optionally the invoices of one dentist), any date.</summary>
    Task<decimal> GetOutstandingAsync(int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>Completed appointments, visits and (when <paramref name="includeMoney"/>) billed amount of every active dentist.</summary>
    Task<IReadOnlyList<DentistPerformanceDto>> GetDentistPerformanceAsync(DateOnly fromDate, DateOnly toDate, DateTime fromUtc, DateTime beforeUtc,
        bool includeMoney, CancellationToken cancellationToken = default);

    /// <summary>Number of visits and of different patients a dentist saw in the range.</summary>
    Task<(int Visits, int DistinctPatients)> GetVisitCountsAsync(int dentistId, DateTime fromUtc, DateTime beforeUtc, CancellationToken cancellationToken = default);
}

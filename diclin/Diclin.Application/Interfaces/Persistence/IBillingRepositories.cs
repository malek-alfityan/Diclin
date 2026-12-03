using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Patient invoice queries. Implemented in Infrastructure (InvoiceRepository).
/// Used by: BillingService.
/// Paged lists use the generic GetPagedAsync (filters are built in BillingService).
/// </summary>
public interface IInvoiceRepository : IGenericRepository<PatientInvoice>
{
    /// <summary>
    /// Invoice with patient, visit dentist, lines (+ service names) and payments (+ who recorded them).
    /// <paramref name="forUpdate"/> = true keeps it tracked so lines/payments can be added and saved. Null when not found.
    /// </summary>
    Task<PatientInvoice?> GetDetailsAsync(int invoiceId, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// The invoice the reception typed today for this patient and dentist that no visit is linked to yet (tracked), or null.
    /// Used when the dentist records the visit: the visit takes over this invoice instead of creating a second one.
    /// </summary>
    Task<PatientInvoice?> GetUnlinkedReceptionInvoiceAsync(int patientId, int dentistId, DateTime fromUtc, CancellationToken cancellationToken = default);

    /// <summary>Today's invoices (read-only) of the given patients, to show them next to finished queue tickets.</summary>
    Task<IReadOnlyList<PatientInvoice>> ListIssuedSinceAsync(IReadOnlyCollection<int> patientIds, DateTime fromUtc, CancellationToken cancellationToken = default);

    /// <summary>Sums of all invoices of one patient (billed, paid, open invoices), calculated in SQL.</summary>
    Task<PatientBalanceDto> GetPatientBalanceAsync(int patientId, int? dentistId, CancellationToken cancellationToken = default);
}

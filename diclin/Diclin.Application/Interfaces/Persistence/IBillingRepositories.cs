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

    /// <summary>Sums of all invoices of one patient (billed, paid, open invoices), calculated in SQL.</summary>
    Task<PatientBalanceDto> GetPatientBalanceAsync(int patientId, CancellationToken cancellationToken = default);
}

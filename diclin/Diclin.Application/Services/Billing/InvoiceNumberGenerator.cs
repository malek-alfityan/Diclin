using System.Globalization;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Services.Appointments;

namespace Diclin.Application.Services.Billing;

/// <summary>
/// Gives the next patient invoice number: INV-yyyyMMdd-0001 (clinic date + running number of that day).
/// Used by: TreatmentService (visit invoices) and BillingService (reception invoices), so both use one numbering.
/// The InvoiceNumber column is unique, so two invoices saved at the very same moment cannot share a number
/// (the second save fails and the user simply saves again).
/// </summary>
// ───── Value reference ─────
// datePrefix     = "INV-20261129-" for today (clinic local date)
// invoicesToday  = invoices already numbered today
public class InvoiceNumberGenerator(IInvoiceRepository invoiceRepository) : IInvoiceNumberGenerator
{
    public async Task<string> NextAsync(CancellationToken cancellationToken = default)
    {
        var datePrefix = $"INV-{BookingRules.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-";
        var invoicesToday = await invoiceRepository.CountAsync(i => i.InvoiceNumber.StartsWith(datePrefix), cancellationToken);
        return $"{datePrefix}{invoicesToday + 1:D4}";
    }
}

/// <summary>Next patient invoice number. Implemented by InvoiceNumberGenerator.</summary>
public interface IInvoiceNumberGenerator
{
    Task<string> NextAsync(CancellationToken cancellationToken = default);
}

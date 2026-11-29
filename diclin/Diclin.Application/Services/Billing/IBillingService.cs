using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Billing;

/// <summary>
/// Patient invoices, payments, refunds and line corrections. Implemented by BillingService.
/// Used by: InvoicesController and PaymentsController (Diclin.Api), later the Secretary MVC area.
/// </summary>
public interface IBillingService
{
    /// <summary>Paged invoices for staff (patient, status, balance, dates, search). Newest first by default.</summary>
    Task<PagedResult<PatientInvoiceSummaryDto>> SearchInvoicesAsync(InvoiceSearchDto invoiceSearch, CancellationToken cancellationToken = default);

    /// <summary>Paged invoices of the signed-in patient and dependents.</summary>
    Task<PagedResult<PatientInvoiceSummaryDto>> SearchMyInvoicesAsync(PagingParams paging, CancellationToken cancellationToken = default);

    /// <summary>One invoice with lines and payment history.</summary>
    Task<PatientInvoiceDto> GetInvoiceAsync(int invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Billed / paid / remaining for one patient. Patients: empty id = self, or a dependent's id.</summary>
    Task<PatientBalanceDto> GetBalanceAsync(int? patientId, CancellationToken cancellationToken = default);

    /// <summary>Records a full or partial payment (never more than the remaining amount).</summary>
    Task<PatientInvoiceDto> RecordPaymentAsync(int invoiceId, RecordPaymentDto recordPaymentDto, CancellationToken cancellationToken = default);

    /// <summary>Admin refund / correction: a negative payment row with a reason.</summary>
    Task<PatientInvoiceDto> RecordRefundAsync(int invoiceId, RecordRefundDto recordRefundDto, CancellationToken cancellationToken = default);

    /// <summary>Paged payment history (cash book) for secretary/admin.</summary>
    Task<PagedResult<PatientPaymentDto>> SearchPaymentsAsync(PaymentSearchDto paymentSearch, CancellationToken cancellationToken = default);

    /// <summary>Paged payments of the signed-in patient and dependents.</summary>
    Task<PagedResult<PatientPaymentDto>> SearchMyPaymentsAsync(PagingParams paging, CancellationToken cancellationToken = default);

    /// <summary>Reception types today's services (queue "Done"); the invoice waits for the dentist's review.</summary>
    Task<PatientInvoiceDto> CreateReceptionInvoiceAsync(CreateReceptionInvoiceDto receptionInvoiceDto, CancellationToken cancellationToken = default);

    /// <summary>Reception invoices waiting for review: a dentist sees own ones, head dentist/admin all.</summary>
    Task<PagedResult<PatientInvoiceSummaryDto>> SearchToReviewAsync(PagingParams paging, CancellationToken cancellationToken = default);

    /// <summary>Dentist confirms a reception invoice (after correcting lines if needed).</summary>
    Task<PatientInvoiceDto> ReviewAsync(int invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Visit dentist or admin adds a forgotten line.</summary>
    Task<PatientInvoiceDto> AddItemAsync(int invoiceId, CreatePatientInvoiceItemDto createItemDto, CancellationToken cancellationToken = default);

    /// <summary>Visit dentist or admin removes a wrong line (total may not drop below the paid amount).</summary>
    Task<PatientInvoiceDto> RemoveItemAsync(int invoiceId, int itemId, CancellationToken cancellationToken = default);
}

using System.ComponentModel.DataAnnotations;
using Diclin.Application.Common.Paging;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

// ---------- Services ----------

/// <summary>
/// Read model of a clinic service and price.
/// Used by: Everyone who picks or views services.
/// Used for: Services list and the service picker in visits.
/// </summary>
public class ServiceDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>
/// Adds a clinic service with default price.
/// Used by: Admin.
/// Used for: Admin area → Services → Create.
/// </summary>
public class CreateServiceDto
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Range(0, 1_000_000)]
    public decimal Price { get; set; }
}

/// <summary>
/// Edits a service, its price, or deactivates it.
/// Used by: Admin.
/// Used for: Admin area → Services → Edit.
/// </summary>
public class UpdateServiceDto : CreateServiceDto
{
    public bool IsActive { get; set; } = true;
}

// ---------- Patient Invoices (separate from material purchase orders in InventoryDtos) ----------

/// <summary>
/// Short read model of a patient invoice: totals and payment status.
/// Used by: Secretary; Patient for own invoices.
/// Used for: Invoice lists and the patient file.
/// </summary>
public class PatientInvoiceSummaryDto
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public DateTime IssueDate { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public int? DentistId { get; set; }
    public string? DentistName { get; set; }

    /// <summary>PendingReview = typed by the reception, the dentist has not checked it yet.</summary>
    public InvoiceReviewStatus ReviewStatus { get; set; }
}

/// <summary>
/// Full patient invoice with its lines.
/// Used by: Secretary; Patient for own invoices.
/// Used for: Invoice details page.
/// </summary>
public class PatientInvoiceDto : PatientInvoiceSummaryDto
{
    public int? TreatmentId { get; set; }
    public int? AppointmentId { get; set; }
    public string? CreatedByName { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? Notes { get; set; }
    public List<PatientInvoiceItemDto> Items { get; set; } = new();
    public List<PatientPaymentDto> Payments { get; set; } = new();
}

/// <summary>
/// Read model of one invoice line: service, price, tooth.
/// Used by: Secretary, Patient.
/// Used for: Lines inside PatientInvoiceDto.
/// </summary>
public class PatientInvoiceItemDto
{
    public int Id { get; set; }
    public int ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;

    /// <summary>Null only inside another dentist's visit read by a regular dentist (money of other dentists is hidden).</summary>
    public decimal? Price { get; set; }
    public string? ToothNumber { get; set; }
}

/// <summary>
/// One service chosen by the dentist in a visit; price defaults to the service price.
/// Used by: Dentist.
/// Used for: Services list inside CreateTreatmentDto.
/// </summary>
public class CreatePatientInvoiceItemDto
{
    [Required]
    public int ServiceId { get; set; }

    [Range(0, 1_000_000)]
    public decimal? Price { get; set; }

    [MaxLength(50)]
    public string? ToothNumber { get; set; }
}

/// <summary>
/// Payment amount, method and note for a patient invoice (full or partial). Creates one PatientPayment row.
/// Used by: Secretary.
/// Used for: Secretary area → Invoice → Record payment.
/// </summary>
public class RecordPaymentDto
{
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    [Range(0.01, 1_000_000)]
    public decimal Amount { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }
}

/// <summary>
/// One recorded payment: amount, method, date and who recorded it.
/// Used by: Secretary, Admin; Patient for own payments.
/// Used for: Payment history on the invoice page and in the patient file.
/// </summary>
public class PatientPaymentDto
{
    public int Id { get; set; }
    public int PatientInvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public int PatientId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public DateTime PaidAt { get; set; }
    public string RecordedByName { get; set; } = string.Empty;
    public string? Notes { get; set; }
}

// ---------- Billing lists, balance, refunds ----------

/// <summary>
/// Filters + paging for the invoices list. All filters are optional.
/// Used by: Staff (GET /api/v1/invoices).
/// Used for: Unpaid invoices, invoices of one patient, invoices of a period, search by number or patient name.
/// </summary>
public class InvoiceSearchDto : PagingParams
{
    public int? PatientId { get; set; }
    public int? DentistId { get; set; }

    /// <summary>PendingReview = reception invoices the dentist still has to check.</summary>
    public InvoiceReviewStatus? ReviewStatus { get; set; }
    public PaymentStatus? PaymentStatus { get; set; }

    /// <summary>true = only invoices with money still to pay (Unpaid or PartiallyPaid).</summary>
    public bool? HasBalance { get; set; }

    /// <summary>First issue day to include (clinic local date).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Last issue day to include (clinic local date).</summary>
    public DateOnly? ToDate { get; set; }

    // SearchTerm (inherited from PagingParams) = part of the invoice number or of the patient name
}

/// <summary>
/// Filters + paging for the payments list (cash book). All filters are optional.
/// Used by: Secretary, Admin (GET /api/v1/payments).
/// Used for: Payment history of a patient, payments of a day, payments recorded by one staff member.
/// </summary>
public class PaymentSearchDto : PagingParams
{
    public int? PatientId { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public int? RecordedByUserId { get; set; }

    /// <summary>First payment day to include (clinic local date).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Last payment day to include (clinic local date).</summary>
    public DateOnly? ToDate { get; set; }
}

/// <summary>
/// Money summary of one patient file: everything billed, paid and still owed.
/// Used by: Staff for any patient; Patient for self and dependents.
/// Used for: The balance box at the top of the patient file.
/// </summary>
public class PatientBalanceDto
{
    public int PatientId { get; set; }
    public decimal TotalBilled { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal Remaining { get; set; }
    public int OpenInvoices { get; set; }
}

/// <summary>
/// Money given back to the patient, or a correction of a payment typed by mistake. Saved as a NEGATIVE payment row,
/// so the payment history stays complete (payments are never edited or deleted).
/// Used by: Admin.
/// Used for: Admin area → Invoice → Refund / correct payment.
/// </summary>
public class RecordRefundDto
{
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    /// <summary>Positive amount to give back; it is stored as a negative payment.</summary>
    [Range(0.01, 1_000_000)]
    public decimal Amount { get; set; }

    /// <summary>Why the money is returned (required for the audit trail).</summary>
    [Required, MaxLength(500)]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>
/// The reception types the services of today's visit (e.g. after the queue "Done" button) so the patient can pay
/// before leaving. The invoice waits for the dentist's review (ReviewStatus = PendingReview).
/// Used by: Secretary, Admin.
/// Used for: Queue board → Done → Enter services.
/// </summary>
public class CreateReceptionInvoiceDto
{
    [Required]
    public int PatientId { get; set; }

    [Required]
    public int DentistId { get; set; }

    /// <summary>Today's appointment of the patient with this dentist (null for a walk-in).</summary>
    public int? AppointmentId { get; set; }

    [MinLength(1)]
    public List<CreatePatientInvoiceItemDto> Items { get; set; } = new();

    [MaxLength(500)]
    public string? Notes { get; set; }
}

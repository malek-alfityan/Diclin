using System.ComponentModel.DataAnnotations;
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
}

/// <summary>
/// Full patient invoice with its lines.
/// Used by: Secretary; Patient for own invoices.
/// Used for: Invoice details page.
/// </summary>
public class PatientInvoiceDto : PatientInvoiceSummaryDto
{
    public int? TreatmentId { get; set; }
    public string? DentistName { get; set; }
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
    public decimal Price { get; set; }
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

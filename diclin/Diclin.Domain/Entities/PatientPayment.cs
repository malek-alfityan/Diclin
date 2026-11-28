using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// One payment (full or partial) made against a patient invoice: amount, method, date and who recorded it.
/// Used by: Secretary records it; Secretary, Admin and the Patient (own) view it.
/// Used for: Payment history in the patient file and on the invoice. PatientInvoice.PaidAmount is the sum of these rows.
/// Payments are never deleted or edited; a mistake is corrected by a new payment record.
/// </summary>
public class PatientPayment : BaseEntity
{
    public int PatientInvoiceId { get; set; }
    public PatientInvoice PatientInvoice { get; set; } = null!;

    /// <summary>Copied from the invoice so the patient file can list all payments directly.</summary>
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    public DateTime PaidAt { get; set; } = DateTime.UtcNow;

    /// <summary>Staff member (usually the secretary) who recorded the payment.</summary>
    public int RecordedByUserId { get; set; }
    public User RecordedByUser { get; set; } = null!;

    [MaxLength(500)]
    public string? Notes { get; set; }
}

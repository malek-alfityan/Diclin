using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// Patient bill for one visit (spec section 8). Fully separate from material purchase orders.
/// Used by: Dentist (created from the visit's services), Secretary (views, records payments), Patient (views own).
/// Used for: Patient account balance: total, paid, remaining, payment status.
/// </summary>
public class PatientInvoice : BaseEntity
{
    [Required, MaxLength(30)]
    public string InvoiceNumber { get; set; } = string.Empty;

    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public int? TreatmentId { get; set; }
    public Treatment? Treatment { get; set; }

    /// <summary>Dentist the services belong to (visit dentist, or the dentist chosen by the reception).</summary>
    public int? DentistId { get; set; }
    public Dentist? Dentist { get; set; }

    /// <summary>Today's appointment the reception billed (null for visits and walk-ins).</summary>
    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    /// <summary>NotRequired for visit invoices; PendingReview → Reviewed for invoices typed by the reception.</summary>
    public InvoiceReviewStatus ReviewStatus { get; set; } = InvoiceReviewStatus.NotRequired;

    /// <summary>Who created the invoice (the dentist for visit invoices, the secretary for reception invoices).</summary>
    public int? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    public int? ReviewedByUserId { get; set; }
    public User? ReviewedByUser { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public DateTime IssueDate { get; set; } = DateTime.UtcNow;

    /// <summary>Sum of item prices (updated when an item is added or removed).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalAmount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal PaidAmount { get; set; }

    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;

    public DateTime? PaidAt { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public ICollection<PatientInvoiceItem> Items { get; set; } = new List<PatientInvoiceItem>();

    /// <summary>Payment history; PaidAmount = sum of these amounts.</summary>
    public ICollection<PatientPayment> Payments { get; set; } = new List<PatientPayment>();

    [NotMapped]
    public decimal RemainingAmount => TotalAmount - PaidAmount;
}

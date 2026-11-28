using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Diclin.Domain.Entities;

/// <summary>
/// One line on a patient invoice = one service with its price and tooth number. No quantity: two fillings are two lines.
/// Used by: Dentist (adds lines when recording a visit).
/// Used for: Invoice details and totals; price is a snapshot so later price changes do not alter old invoices.
/// </summary>
public class PatientInvoiceItem : BaseEntity
{
    public int PatientInvoiceId { get; set; }
    public PatientInvoice PatientInvoice { get; set; } = null!;

    public int ServiceId { get; set; }
    public Service Service { get; set; } = null!;

    /// <summary>
    /// Price at the time of service. Copied from Service.Price and editable by the dentist;
    /// later changes to the service price do not affect it.
    /// </summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; }

    [MaxLength(50)]
    public string? ToothNumber { get; set; }
}

using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Diclin.Domain.Entities;

/// <summary>
/// A service the clinic offers with its default price (spec section 7).
/// Used by: Admin (manages list and prices), Dentist (selects services in a visit).
/// Used for: Lines of patient invoices and proposed services in treatment plans.
/// </summary>
public class Service : BaseEntity
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; }

    /// <summary>Services are deactivated instead of deleted so old invoices stay intact.</summary>
    public bool IsActive { get; set; } = true;

    public ICollection<PatientInvoiceItem> InvoiceItems { get; set; } = new List<PatientInvoiceItem>();
}

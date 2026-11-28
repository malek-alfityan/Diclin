using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// A request to buy clinic materials (spec section 15). Separate from patient invoices.
/// Used by: Secretary and Admin (create, edit, track), Dentist (if permitted).
/// Used for: Restocking: Draft → Submitted → Ordered → Received updates inventory.
/// </summary>
public class PurchaseOrder : BaseEntity
{
    [Required, MaxLength(30)]
    public string OrderNumber { get; set; } = string.Empty;

    public int CreatedByUserId { get; set; }
    public User CreatedByUser { get; set; } = null!;

    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReceivedAt { get; set; }

    public ICollection<PurchaseOrderItem> Items { get; set; } = new List<PurchaseOrderItem>();

    [NotMapped]
    public decimal TotalCost => Items.Sum(i => i.LineTotal);
}

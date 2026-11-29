using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations.Schema;

namespace Diclin.Domain.Entities;

/// <summary>
/// One material line on a purchase order: item, quantity, unit price.
/// Used by: Secretary and Admin.
/// Used for: Purchase order details and total cost.
/// </summary>
public class PurchaseOrderItem : BaseEntity
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public int InventoryItemId { get; set; }
    public InventoryItem InventoryItem { get; set; } = null!;

    public int Quantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitPrice { get; set; }

    /// <summary>How much of <see cref="Quantity"/> has arrived so far (partial deliveries add up here).</summary>
    public int ReceivedQuantity { get; set; }

    [NotMapped]
    public decimal LineTotal => UnitPrice * Quantity;

    /// <summary>Ordered quantity still expected from the supplier.</summary>
    [NotMapped]
    public int RemainingQuantity => Quantity - ReceivedQuantity;
}

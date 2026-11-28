using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// One change to an inventory item's quantity: how much, why, the quantity after it, and who did it.
/// Used by: Inventory service writes a row on every stock change (manual adjustment or received purchase order).
/// Used for: Stock history page per item; tracing who used or adjusted materials. Rows are never edited or deleted.
/// </summary>
public class StockMovement : BaseEntity
{
    public int InventoryItemId { get; set; }
    public InventoryItem InventoryItem { get; set; } = null!;

    public StockMovementType MovementType { get; set; }

    /// <summary>Positive = stock added, negative = stock removed.</summary>
    public int QuantityChange { get; set; }

    /// <summary>Item quantity right after this movement.</summary>
    public int QuantityAfter { get; set; }

    [MaxLength(200)]
    public string? Reason { get; set; }

    /// <summary>Set when the movement comes from receiving a purchase order.</summary>
    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }

    public int PerformedByUserId { get; set; }
    public User PerformedByUser { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

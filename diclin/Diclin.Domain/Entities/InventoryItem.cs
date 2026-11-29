using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Diclin.Domain.Entities;

/// <summary>
/// A clinic material in stock with quantity, minimum quantity and price (spec section 14).
/// Used by: Secretary and Admin (manage), Dentist (if permitted).
/// Used for: Low-stock list (IsLowStock) and lines of purchase orders.
/// </summary>
public class InventoryItem : BaseEntity
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Unit { get; set; }

    public int Quantity { get; set; }

    public int MinimumQuantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; }

    /// <summary>
    /// Items are deactivated instead of deleted (archive): old orders and stock history keep pointing to them.
    /// Inactive items are hidden from new purchase orders and from the default stock list.
    /// </summary>
    public bool IsActive { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<PurchaseOrderItem> PurchaseOrderItems { get; set; } = new List<PurchaseOrderItem>();

    /// <summary>Every quantity change of this item (who, when, why).</summary>
    public ICollection<StockMovement> StockMovements { get; set; } = new List<StockMovement>();

    [NotMapped]
    public bool IsLowStock => Quantity <= MinimumQuantity;
}

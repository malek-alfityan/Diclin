using System.ComponentModel.DataAnnotations;
using Diclin.Application.Common.Paging;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

// ---------- Inventory ----------

/// <summary>
/// Read model of a stock item with low-stock flag.
/// Used by: Secretary, Admin, Dentist (if permitted).
/// Used for: Inventory list and low-stock list.
/// </summary>
public class InventoryItemDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public int Quantity { get; set; }
    public int MinimumQuantity { get; set; }
    public decimal Price { get; set; }
    public bool IsLowStock { get; set; }
    public bool IsActive { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Filters + paging for the stock list.
/// Used by: Staff (GET /api/v1/inventory).
/// Used for: Stock list, low-stock list (lowStockOnly=true), search by name (searchTerm).
/// </summary>
public class InventorySearchDto : PagingParams
{
    /// <summary>true = only items at or below their minimum quantity.</summary>
    public bool LowStockOnly { get; set; }

    /// <summary>true = also show archived (inactive) items.</summary>
    public bool IncludeInactive { get; set; }
}

/// <summary>
/// Filters + paging for the stock history (movements).
/// Used by: Staff (GET /api/v1/inventory/movements).
/// Used for: History of one item, usage of a period, changes made by one person.
/// </summary>
public class StockMovementSearchDto : PagingParams
{
    public int? InventoryItemId { get; set; }
    public StockMovementType? MovementType { get; set; }
    public int? PerformedByUserId { get; set; }

    /// <summary>First day to include (clinic local date).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Last day to include (clinic local date).</summary>
    public DateOnly? ToDate { get; set; }
}

/// <summary>
/// Adds a stock item.
/// Used by: Secretary, Admin.
/// Used for: Inventory → Create.
/// </summary>
public class CreateInventoryItemDto
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Unit { get; set; }

    [Range(0, int.MaxValue)]
    public int Quantity { get; set; }

    [Range(0, int.MaxValue)]
    public int MinimumQuantity { get; set; }

    [Range(0, 1_000_000)]
    public decimal Price { get; set; }
}

/// <summary>
/// Edits a stock item or archives it (IsActive = false). The QUANTITY is not edited here:
/// it changes only through stock adjustments and received purchase orders, so every change has a history row.
/// Used by: Secretary, Admin.
/// Used for: Inventory → Edit.
/// </summary>
public class UpdateInventoryItemDto
{
    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Unit { get; set; }

    [Range(0, int.MaxValue)]
    public int MinimumQuantity { get; set; }

    [Range(0, 1_000_000)]
    public decimal Price { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Adds or consumes stock (positive = add, negative = consume) with a reason. Creates one StockMovement row.
/// Used by: Secretary, Admin, Dentist (dentists use the materials, so they record usage, damage and stock counts too).
/// Used for: Inventory → Adjust quantity.
/// </summary>
public class AdjustStockDto
{
    /// <summary>Usage, Adjustment or Damaged. PurchaseReceived is set automatically when an order is received.</summary>
    public StockMovementType MovementType { get; set; } = StockMovementType.Adjustment;

    [Required]
    public int Change { get; set; }

    [MaxLength(200)]
    public string? Reason { get; set; }
}

// ---------- Purchase Orders ----------

/// <summary>
/// Read model of a material purchase order with lines and total.
/// Used by: Secretary, Admin.
/// Used for: Purchase orders list and details.
/// </summary>
public class PurchaseOrderDto
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public PurchaseOrderStatus Status { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public decimal TotalCost { get; set; }

    /// <summary>Cost of what has actually arrived (less than TotalCost after a partial delivery).</summary>
    public decimal ReceivedCost { get; set; }

    public List<PurchaseOrderItemDto> Items { get; set; } = new();
}

/// <summary>
/// Read model of one purchase order line.
/// Used by: Secretary, Admin.
/// Used for: Lines inside PurchaseOrderDto.
/// </summary>
public class PurchaseOrderItemDto
{
    public int Id { get; set; }
    public int InventoryItemId { get; set; }
    public string InventoryItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public int ReceivedQuantity { get; set; }
    public int RemainingQuantity { get; set; }
}

/// <summary>
/// Creates a material purchase order with its lines.
/// Used by: Secretary, Admin, Dentist (if permitted).
/// Used for: Purchase orders → Create.
/// </summary>
public class CreatePurchaseOrderDto
{
    [MaxLength(500)]
    public string? Notes { get; set; }

    [MinLength(1)]
    public List<CreatePurchaseOrderItemDto> Items { get; set; } = new();
}

/// <summary>
/// One material line in a new purchase order; price defaults to the item price.
/// Used by: Secretary, Admin.
/// Used for: Lines inside CreatePurchaseOrderDto.
/// </summary>
public class CreatePurchaseOrderItemDto
{
    [Required]
    public int InventoryItemId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }

    /// <summary>If omitted, the item's current price is used.</summary>
    [Range(0, 1_000_000)]
    public decimal? UnitPrice { get; set; }
}

/// <summary>
/// Edits the notes and lines of a DRAFT purchase order (lines are replaced by this list).
/// Used by: Secretary, Admin.
/// Used for: Purchase orders → Edit.
/// </summary>
public class UpdatePurchaseOrderDto : CreatePurchaseOrderDto
{
}

/// <summary>
/// Moves a purchase order to its next status (Submitted, Draft, Ordered, Cancelled).
/// Receiving is NOT done here: use ReceivePurchaseOrderDto (POST /purchase-orders/{id}/receive).
/// Used by: Secretary, Admin (Submitted → Ordered is the admin's approval).
/// Used for: Purchase orders → Submit / Send back / Approve / Cancel.
/// </summary>
public class ChangePurchaseOrderStatusDto
{
    [Required]
    public PurchaseOrderStatus NewStatus { get; set; }
}

/// <summary>
/// Filters + paging for the purchase orders list.
/// Used by: Secretary, Admin (GET /api/v1/purchase-orders).
/// Used for: Orders waiting for approval, orders not received yet, orders of a period, search by order number.
/// </summary>
public class PurchaseOrderSearchDto : PagingParams
{
    public PurchaseOrderStatus? Status { get; set; }

    /// <summary>First creation day to include (clinic local date).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Last creation day to include (clinic local date).</summary>
    public DateOnly? ToDate { get; set; }
}

/// <summary>
/// One row of an item's stock history: change, quantity after, reason and who did it.
/// Used by: Secretary, Admin.
/// Used for: Inventory → Item → Stock history.
/// </summary>
public class StockMovementDto
{
    public int Id { get; set; }
    public int InventoryItemId { get; set; }
    public string InventoryItemName { get; set; } = string.Empty;
    public StockMovementType MovementType { get; set; }
    public int QuantityChange { get; set; }
    public int QuantityAfter { get; set; }
    public string? Reason { get; set; }
    public int? PurchaseOrderId { get; set; }
    public string PerformedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// One delivery from the supplier. Mode Full = everything still expected arrived;
/// Mode Partial = only the quantities in Lines arrived (lines not listed, or 0, did not arrive this time).
/// Used by: Secretary, Admin.
/// Used for: Purchase orders → Receive (radio button / dropdown: full or partial).
/// </summary>
public class ReceivePurchaseOrderDto
{
    public PurchaseReceiveMode Mode { get; set; } = PurchaseReceiveMode.Full;

    /// <summary>Partial mode only: quantity that arrived for each order line.</summary>
    public List<ReceivePurchaseOrderLineDto> Lines { get; set; } = new();

    /// <summary>
    /// Partial mode only: true = close the order now; what did not arrive is treated as not available
    /// (order becomes Received). false = keep waiting for the rest (PartiallyReceived).
    /// </summary>
    public bool CloseRemaining { get; set; }

    /// <summary>e.g. "Composite not available until next month". Saved on the stock history rows.</summary>
    [MaxLength(150)]
    public string? Notes { get; set; }
}

/// <summary>
/// Quantity that arrived for one order line in a partial delivery.
/// Used by: Secretary, Admin.
/// Used for: Lines inside ReceivePurchaseOrderDto.
/// </summary>
public class ReceivePurchaseOrderLineDto
{
    [Required]
    public int PurchaseOrderItemId { get; set; }

    [Range(0, int.MaxValue)]
    public int ReceivedQuantity { get; set; }
}

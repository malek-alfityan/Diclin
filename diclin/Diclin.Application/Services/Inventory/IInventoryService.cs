using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;

namespace Diclin.Application.Services.Inventory;

/// <summary>
/// Stock items and stock history. Implemented by InventoryService.
/// Used by: InventoryController (Diclin.Api); PurchaseOrderService (ApplyMovement when an order is received).
/// </summary>
public interface IInventoryService
{
    /// <summary>Paged stock list (low stock only, include archived, search by name).</summary>
    Task<PagedResult<InventoryItemDto>> SearchItemsAsync(InventorySearchDto inventorySearch, CancellationToken cancellationToken = default);

    Task<InventoryItemDto> GetItemAsync(int inventoryItemId, CancellationToken cancellationToken = default);

    /// <summary>New item; its opening quantity is written as the first stock movement.</summary>
    Task<InventoryItemDto> CreateItemAsync(CreateInventoryItemDto createItemDto, CancellationToken cancellationToken = default);

    /// <summary>Edits name, unit, minimum, price or archives the item. Never the quantity.</summary>
    Task<InventoryItemDto> UpdateItemAsync(int inventoryItemId, UpdateInventoryItemDto updateItemDto, CancellationToken cancellationToken = default);

    /// <summary>Usage / Damaged / Adjustment, with one history row.</summary>
    Task<InventoryItemDto> AdjustStockAsync(int inventoryItemId, AdjustStockDto adjustStockDto, CancellationToken cancellationToken = default);

    /// <summary>Paged stock history (item, type, who, dates). Newest first by default.</summary>
    Task<PagedResult<StockMovementDto>> SearchMovementsAsync(StockMovementSearchDto movementSearch, CancellationToken cancellationToken = default);

    /// <summary>
    /// The ONLY place that changes a quantity: updates the tracked item and adds its StockMovement row
    /// (saved by the caller's SaveChangesAsync). The caller checks the rules first.
    /// </summary>
    StockMovement ApplyMovement(InventoryItem trackedItem, StockMovementType movementType, int quantityChange, string? reason, int? purchaseOrderId);
}

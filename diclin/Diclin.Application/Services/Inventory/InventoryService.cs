using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Inventory;

/// <summary>
/// Stock items and stock history.
/// Used by: InventoryController through IInventoryService; PurchaseOrderService uses ApplyMovement when an order is received.
/// Rules:
///   - EVERY quantity change writes one StockMovement row (type, +/- change, quantity after, reason, who, when).
///     The quantity is never edited directly: not on create (the opening quantity becomes the first movement),
///     not on edit (UpdateInventoryItemDto has no quantity).
///   - Movement types typed by people: Usage (negative), Damaged (negative), Adjustment (+ or −, after a stock count).
///     PurchaseReceived is written only by receiving a purchase order.
///   - Adjustment and Damaged need a reason. Stock can never go below 0 (422).
///   - Dentists use the materials, so they record every stock change too (Usage, Damaged, Adjustment).
///     Adding and editing items: every staff member, dentists included (they know which materials they need).
///     Archiving or restoring an item (IsActive) stays with the secretary and the admin: it hides the item from everyone.
///     To ask for new stock a dentist writes a draft purchase order with a note (PurchaseOrderService).
///   - Item names are unique (409). Items are archived (IsActive = false), never deleted.
///   - Low stock = quantity at or below the item's minimum quantity.
/// </summary>
// ───── Value reference ─────
// inventorySearch  = filters + paging for the stock list (low stock only, include archived, search text)
// movementSearch   = filters + paging for the stock history (item, type, who, dates)
// itemFilter       = final WHERE condition for items
// movementFilter   = final WHERE condition for movements
// savedItem        = the InventoryItem row after saving (returned as InventoryItemDto)
// newMovement      = the StockMovement row written for this change
public class InventoryService(
    IGenericRepository<InventoryItem> inventoryItemRepository,
    IGenericRepository<StockMovement> stockMovementRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<InventoryService> logger) : IInventoryService
{
    /// <summary>Movement types that always remove stock.</summary>
    private static readonly StockMovementType[] RemovingTypes = [StockMovementType.Usage, StockMovementType.Damaged];

    /// <summary>Sort keys for items (?sortBy=). Default: name.</summary>
    private static readonly Dictionary<string, Expression<Func<InventoryItem, object>>> ItemSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = i => i.Name,
        ["quantity"] = i => i.Quantity,
        ["updatedAt"] = i => i.UpdatedAt
    };

    /// <summary>Sort keys for movements (?sortBy=). Default: newest first.</summary>
    private static readonly Dictionary<string, Expression<Func<StockMovement, object>>> MovementSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["createdAt"] = m => m.CreatedAt,
        ["quantityChange"] = m => m.QuantityChange
    };

    // ---------- Items ----------

    public async Task<PagedResult<InventoryItemDto>> SearchItemsAsync(InventorySearchDto inventorySearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<InventoryItem, bool>> itemFilter = i => true;
        if (!inventorySearch.IncludeInactive)
            itemFilter = itemFilter.And(i => i.IsActive);
        if (inventorySearch.LowStockOnly)
            itemFilter = itemFilter.And(i => i.Quantity <= i.MinimumQuantity);

        var searchWords = (inventorySearch.SearchTerm ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5);
        foreach (var searchWord in searchWords)
            itemFilter = itemFilter.And(i => i.Name.Contains(searchWord));

        var itemsQuery = new PagedQuery<InventoryItem>(inventorySearch)
        {
            Filter = itemFilter,
            OrderBy = ItemSorts.ToOrderBy(inventorySearch, defaultSort: i => i.Name)
        };
        var pagedItems = await inventoryItemRepository.GetPagedAsync(itemsQuery, cancellationToken);
        return pagedItems.Map(mapper.Map<InventoryItemDto>);
    }

    public async Task<InventoryItemDto> GetItemAsync(int inventoryItemId, CancellationToken cancellationToken = default)
        => mapper.Map<InventoryItemDto>(await LoadItemAsync(inventoryItemId, cancellationToken));

    public async Task<InventoryItemDto> CreateItemAsync(CreateInventoryItemDto createItemDto, CancellationToken cancellationToken = default)
    {
        var itemName = createItemDto.Name.Trim();
        await EnsureNameIsFreeAsync(itemName, exceptItemId: null, cancellationToken);

        var savedItem = mapper.Map<InventoryItem>(createItemDto);
        savedItem.Name = itemName;
        savedItem.Unit = Clean(createItemDto.Unit);
        savedItem.IsActive = true;
        savedItem.Quantity = 0;
        savedItem.UpdatedAt = DateTime.UtcNow;

        // The opening quantity is the item's first history row
        if (createItemDto.Quantity > 0)
            ApplyMovement(savedItem, StockMovementType.Adjustment, createItemDto.Quantity, "Opening stock", purchaseOrderId: null);

        await inventoryItemRepository.AddAsync(savedItem, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Inventory item {InventoryItemId} ({ItemName}) created with {Quantity} by user {UserId}",
            savedItem.Id, itemName, savedItem.Quantity, currentUser.UserId);
        return mapper.Map<InventoryItemDto>(savedItem);
    }

    public async Task<InventoryItemDto> UpdateItemAsync(int inventoryItemId, UpdateInventoryItemDto updateItemDto, CancellationToken cancellationToken = default)
    {
        var savedItem = await LoadItemAsync(inventoryItemId, cancellationToken);
        if (currentUser.Role == UserRole.Dentist && updateItemDto.IsActive != savedItem.IsActive)
            throw new ForbiddenException("Only the secretary or the admin can archive or restore an inventory item.");

        var itemName = updateItemDto.Name.Trim();
        await EnsureNameIsFreeAsync(itemName, exceptItemId: inventoryItemId, cancellationToken);

        mapper.Map(updateItemDto, savedItem);
        savedItem.Name = itemName;
        savedItem.Unit = Clean(updateItemDto.Unit);
        savedItem.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Inventory item {InventoryItemId} edited by user {UserId} (active {IsActive})", inventoryItemId, currentUser.UserId, savedItem.IsActive);
        return mapper.Map<InventoryItemDto>(savedItem);
    }

    // ---------- Stock changes ----------

    public async Task<InventoryItemDto> AdjustStockAsync(int inventoryItemId, AdjustStockDto adjustStockDto, CancellationToken cancellationToken = default)
    {
        var movementType = adjustStockDto.MovementType;
        var reason = Clean(adjustStockDto.Reason);

        if (movementType == StockMovementType.PurchaseReceived)
            throw new ValidationException(nameof(adjustStockDto.MovementType), "Stock from suppliers is added by receiving a purchase order.");
        if (adjustStockDto.Change == 0)
            throw new ValidationException(nameof(adjustStockDto.Change), "The change cannot be 0.");
        if (RemovingTypes.Contains(movementType) && adjustStockDto.Change > 0)
            throw new ValidationException(nameof(adjustStockDto.Change), $"{movementType} removes stock: send a negative number.");
        if (movementType is StockMovementType.Adjustment or StockMovementType.Damaged && reason is null)
            throw new ValidationException(nameof(adjustStockDto.Reason), "Please write the reason for this change.");

        var savedItem = await LoadItemAsync(inventoryItemId, cancellationToken);
        if (savedItem.Quantity + adjustStockDto.Change < 0)
            throw new BusinessRuleException($"Not enough stock: only {savedItem.Quantity} {savedItem.Unit ?? "units"} left.");

        var newMovement = ApplyMovement(savedItem, movementType, adjustStockDto.Change, reason, purchaseOrderId: null);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Stock of item {InventoryItemId}: {MovementType} {Change} → {QuantityAfter} by user {UserId}",
            inventoryItemId, movementType, newMovement.QuantityChange, newMovement.QuantityAfter, currentUser.UserId);
        if (savedItem.IsLowStock)
            logger.LogWarning("Inventory item {InventoryItemId} ({ItemName}) is low: {Quantity} ≤ {MinimumQuantity}",
                savedItem.Id, savedItem.Name, savedItem.Quantity, savedItem.MinimumQuantity);
        return mapper.Map<InventoryItemDto>(savedItem);
    }

    /// <inheritdoc />
    public StockMovement ApplyMovement(InventoryItem trackedItem, StockMovementType movementType, int quantityChange, string? reason, int? purchaseOrderId)
    {
        trackedItem.Quantity += quantityChange;
        trackedItem.UpdatedAt = DateTime.UtcNow;

        var newMovement = new StockMovement
        {
            MovementType = movementType,
            QuantityChange = quantityChange,
            QuantityAfter = trackedItem.Quantity,
            Reason = reason,
            PurchaseOrderId = purchaseOrderId,
            PerformedByUserId = currentUser.UserId ?? throw new UnauthorizedException("Sign in again."),
            CreatedAt = DateTime.UtcNow
        };
        trackedItem.StockMovements.Add(newMovement);
        return newMovement;
    }

    public async Task<PagedResult<StockMovementDto>> SearchMovementsAsync(StockMovementSearchDto movementSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<StockMovement, bool>> movementFilter = m => true;
        if (movementSearch.InventoryItemId is not null)
            movementFilter = movementFilter.And(m => m.InventoryItemId == movementSearch.InventoryItemId);
        if (movementSearch.MovementType is not null)
            movementFilter = movementFilter.And(m => m.MovementType == movementSearch.MovementType);
        if (movementSearch.PerformedByUserId is not null)
            movementFilter = movementFilter.And(m => m.PerformedByUserId == movementSearch.PerformedByUserId);

        var movementRange = LocalDateRange.FromLocalDays(movementSearch.FromDate, movementSearch.ToDate);
        if (movementRange.FromUtc is { } fromUtc)
            movementFilter = movementFilter.And(m => m.CreatedAt >= fromUtc);
        if (movementRange.BeforeUtc is { } beforeUtc)
            movementFilter = movementFilter.And(m => m.CreatedAt < beforeUtc);

        var movementsQuery = new PagedQuery<StockMovement>(movementSearch)
        {
            Filter = movementFilter,
            OrderBy = movementSearch.SortBy is null
                ? query => query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
                : MovementSorts.ToOrderBy(movementSearch, defaultSort: m => m.CreatedAt)
        };
        movementsQuery.Includes.Add(m => m.InventoryItem);
        movementsQuery.Includes.Add(m => m.PerformedByUser);

        var pagedMovements = await stockMovementRepository.GetPagedAsync(movementsQuery, cancellationToken);
        return pagedMovements.Map(mapper.Map<StockMovementDto>);
    }

    // ---------- Helpers ----------

    private async Task<InventoryItem> LoadItemAsync(int inventoryItemId, CancellationToken cancellationToken)
        => await inventoryItemRepository.GetByIdAsync(inventoryItemId, cancellationToken)
           ?? throw new NotFoundException("Inventory item", inventoryItemId);

    private async Task EnsureNameIsFreeAsync(string itemName, int? exceptItemId, CancellationToken cancellationToken)
    {
        if (await inventoryItemRepository.ExistsAsync(i => i.Name == itemName && i.Id != exceptItemId, cancellationToken))
            throw new ConflictException("An inventory item with this name already exists.");
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

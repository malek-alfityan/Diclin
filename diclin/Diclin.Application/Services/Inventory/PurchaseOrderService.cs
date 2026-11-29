using System.Globalization;
using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Application.Services.Appointments;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Inventory;

/// <summary>
/// Material purchase orders (buying from suppliers). Fully separate from patient invoices.
/// Used by: PurchaseOrdersController through IPurchaseOrderService (Secretary, Admin).
/// Rules:
///   - Workflow:  Draft → Submitted → Ordered → Received
///                Draft → Cancelled;  Submitted → Draft (sent back for changes) | Cancelled;  Ordered → Cancelled.
///                Received and Cancelled are final.
///   - Submitted → Ordered is the ADMIN's approval of the spending (secretary → 403).
///   - Lines: active stock items only, quantity ≥ 1, one line per item, at most 100 lines.
///     Unit price = typed price or the item's current price. Lines can be changed only while the order is Draft.
///   - Receiving adds every line's quantity to stock through InventoryService.ApplyMovement
///     (one PurchaseReceived history row per line, linked to the order) and sets the item price to the last purchase price.
///     It happens once: a Received order cannot change any more.
///   - Order numbers: PO-yyyyMMdd-0001 (daily running number, unique column).
/// </summary>
// ───── Value reference ─────
// orderSearch      = filters + paging for the orders list (status, dates, order number)
// orderFilter      = final WHERE condition built from orderSearch
// savedOrder       = the PurchaseOrder row after saving (returned as PurchaseOrderDto)
// orderLines       = the lines built from the client's list (checked items and prices)
// oldStatus/newStatus = status before and after a status change
public class PurchaseOrderService(
    IPurchaseOrderRepository purchaseOrderRepository,
    IGenericRepository<PurchaseOrderItem> orderLineRepository,
    IGenericRepository<InventoryItem> inventoryItemRepository,
    IInventoryService inventoryService,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<PurchaseOrderService> logger) : IPurchaseOrderService
{
    public const int MaxLines = 100;

    /// <summary>Allowed status changes.</summary>
    private static readonly Dictionary<PurchaseOrderStatus, PurchaseOrderStatus[]> AllowedStatusChanges = new()
    {
        [PurchaseOrderStatus.Draft] = [PurchaseOrderStatus.Submitted, PurchaseOrderStatus.Cancelled],
        [PurchaseOrderStatus.Submitted] = [PurchaseOrderStatus.Ordered, PurchaseOrderStatus.Draft, PurchaseOrderStatus.Cancelled],
        [PurchaseOrderStatus.Ordered] = [PurchaseOrderStatus.Received, PurchaseOrderStatus.Cancelled],
        [PurchaseOrderStatus.Received] = [],
        [PurchaseOrderStatus.Cancelled] = []
    };

    /// <summary>Sort keys (?sortBy=). Default: newest order first.</summary>
    private static readonly Dictionary<string, Expression<Func<PurchaseOrder, object>>> OrderSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["createdAt"] = o => o.CreatedAt,
        ["status"] = o => o.Status,
        ["orderNumber"] = o => o.OrderNumber
    };

    // ---------- Read ----------

    public async Task<PagedResult<PurchaseOrderDto>> SearchAsync(PurchaseOrderSearchDto orderSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<PurchaseOrder, bool>> orderFilter = o => true;
        if (orderSearch.Status is not null)
            orderFilter = orderFilter.And(o => o.Status == orderSearch.Status);

        var createdRange = LocalDateRange.FromLocalDays(orderSearch.FromDate, orderSearch.ToDate);
        if (createdRange.FromUtc is { } fromUtc)
            orderFilter = orderFilter.And(o => o.CreatedAt >= fromUtc);
        if (createdRange.BeforeUtc is { } beforeUtc)
            orderFilter = orderFilter.And(o => o.CreatedAt < beforeUtc);

        var orderNumberPart = orderSearch.SearchTerm?.Trim();
        if (!string.IsNullOrEmpty(orderNumberPart))
            orderFilter = orderFilter.And(o => o.OrderNumber.Contains(orderNumberPart));

        var ordersQuery = new PagedQuery<PurchaseOrder>(orderSearch)
        {
            Filter = orderFilter,
            OrderBy = orderSearch.SortBy is null
                ? query => query.OrderByDescending(o => o.CreatedAt)
                : OrderSorts.ToOrderBy(orderSearch, defaultSort: o => o.CreatedAt)
        };
        ordersQuery.Includes.Add(o => o.CreatedByUser);
        ordersQuery.Includes.Add(o => o.Items);

        var pagedOrders = await purchaseOrderRepository.GetPagedAsync(ordersQuery, cancellationToken);
        return pagedOrders.Map(mapper.Map<PurchaseOrderDto>);
    }

    public async Task<PurchaseOrderDto> GetAsync(int purchaseOrderId, CancellationToken cancellationToken = default)
        => mapper.Map<PurchaseOrderDto>(await purchaseOrderRepository.GetDetailsAsync(purchaseOrderId, forUpdate: false, cancellationToken)
           ?? throw new NotFoundException("Purchase order", purchaseOrderId));

    // ---------- Create / edit ----------

    public async Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderDto createOrderDto, CancellationToken cancellationToken = default)
    {
        var orderLines = await BuildLinesAsync(createOrderDto.Items, cancellationToken);

        var savedOrder = mapper.Map<PurchaseOrder>(createOrderDto);
        savedOrder.OrderNumber = await NextOrderNumberAsync(cancellationToken);
        savedOrder.CreatedByUserId = currentUser.UserId ?? throw new UnauthorizedException("Sign in again.");
        savedOrder.Status = PurchaseOrderStatus.Draft;
        savedOrder.CreatedAt = DateTime.UtcNow;
        savedOrder.Notes = Clean(createOrderDto.Notes);
        savedOrder.Items = orderLines;

        await purchaseOrderRepository.AddAsync(savedOrder, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Purchase order {OrderNumber} created by user {UserId} with {LineCount} lines",
            savedOrder.OrderNumber, currentUser.UserId, orderLines.Count);
        return await GetAsync(savedOrder.Id, cancellationToken);
    }

    public async Task<PurchaseOrderDto> UpdateAsync(int purchaseOrderId, UpdatePurchaseOrderDto updateOrderDto, CancellationToken cancellationToken = default)
    {
        var savedOrder = await LoadForUpdateAsync(purchaseOrderId, cancellationToken);
        if (savedOrder.Status != PurchaseOrderStatus.Draft)
            throw new BusinessRuleException($"Only draft orders can be edited (this one is {savedOrder.Status}). Send it back to Draft first.");

        var orderLines = await BuildLinesAsync(updateOrderDto.Items, cancellationToken);

        // The client's list replaces the old lines
        foreach (var oldLine in savedOrder.Items.ToList())
        {
            savedOrder.Items.Remove(oldLine);
            orderLineRepository.Remove(oldLine);
        }
        foreach (var newLine in orderLines)
            savedOrder.Items.Add(newLine);

        mapper.Map(updateOrderDto, savedOrder);
        savedOrder.Notes = Clean(updateOrderDto.Notes);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Purchase order {OrderNumber} edited by user {UserId}", savedOrder.OrderNumber, currentUser.UserId);
        return await GetAsync(purchaseOrderId, cancellationToken);
    }

    // ---------- Status ----------

    public async Task<PurchaseOrderDto> ChangeStatusAsync(int purchaseOrderId, ChangePurchaseOrderStatusDto changeStatusDto, CancellationToken cancellationToken = default)
    {
        var savedOrder = await LoadForUpdateAsync(purchaseOrderId, cancellationToken);
        var oldStatus = savedOrder.Status;
        var newStatus = changeStatusDto.NewStatus;

        if (!AllowedStatusChanges[oldStatus].Contains(newStatus))
            throw new BusinessRuleException($"A purchase order cannot change from {oldStatus} to {newStatus}.");
        if (newStatus == PurchaseOrderStatus.Ordered && currentUser.Role != UserRole.Admin)
            throw new ForbiddenException("Only the admin can approve a purchase order.");

        if (newStatus == PurchaseOrderStatus.Received)
        {
            foreach (var orderLine in savedOrder.Items)
            {
                inventoryService.ApplyMovement(orderLine.InventoryItem, StockMovementType.PurchaseReceived,
                    orderLine.Quantity, $"Purchase order {savedOrder.OrderNumber}", savedOrder.Id);
                orderLine.InventoryItem.Price = orderLine.UnitPrice;  // last purchase price
            }
            savedOrder.ReceivedAt = DateTime.UtcNow;
        }

        savedOrder.Status = newStatus;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Purchase order {OrderNumber}: {OldStatus} → {NewStatus} by user {UserId}",
            savedOrder.OrderNumber, oldStatus, newStatus, currentUser.UserId);
        return await GetAsync(purchaseOrderId, cancellationToken);
    }

    // ---------- Helpers ----------

    private async Task<PurchaseOrder> LoadForUpdateAsync(int purchaseOrderId, CancellationToken cancellationToken)
        => await purchaseOrderRepository.GetDetailsAsync(purchaseOrderId, forUpdate: true, cancellationToken)
           ?? throw new NotFoundException("Purchase order", purchaseOrderId);

    private async Task<List<PurchaseOrderItem>> BuildLinesAsync(List<CreatePurchaseOrderItemDto> requestedLines, CancellationToken cancellationToken)
    {
        if (requestedLines.Count == 0)
            throw new ValidationException(nameof(CreatePurchaseOrderDto.Items), "Add at least one item to the order.");
        if (requestedLines.Count > MaxLines)
            throw new ValidationException(nameof(CreatePurchaseOrderDto.Items), $"An order can have at most {MaxLines} lines.");

        var itemIds = requestedLines.Select(l => l.InventoryItemId).ToList();
        if (itemIds.Distinct().Count() != itemIds.Count)
            throw new ValidationException(nameof(CreatePurchaseOrderDto.Items), "Each item can appear only once in an order. Change its quantity instead.");

        var activeItems = (await inventoryItemRepository.ListAsync(i => itemIds.Contains(i.Id) && i.IsActive, cancellationToken))
            .ToDictionary(i => i.Id);
        var missingItemId = itemIds.FirstOrDefault(id => !activeItems.ContainsKey(id));
        if (missingItemId != 0)
            throw new ValidationException(nameof(CreatePurchaseOrderDto.Items), $"Inventory item {missingItemId} does not exist or is archived.");

        return requestedLines.Select(requestedLine =>
        {
            var orderLine = mapper.Map<PurchaseOrderItem>(requestedLine);
            orderLine.UnitPrice = requestedLine.UnitPrice ?? activeItems[requestedLine.InventoryItemId].Price;
            return orderLine;
        }).ToList();
    }

    private async Task<string> NextOrderNumberAsync(CancellationToken cancellationToken)
    {
        var datePrefix = $"PO-{BookingRules.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-";
        var ordersToday = await purchaseOrderRepository.CountAsync(o => o.OrderNumber.StartsWith(datePrefix), cancellationToken);
        return $"{datePrefix}{ordersToday + 1:D4}";
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

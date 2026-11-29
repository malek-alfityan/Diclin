using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Inventory;

/// <summary>
/// Material purchase orders. Implemented by PurchaseOrderService.
/// Used by: PurchaseOrdersController (Diclin.Api).
/// </summary>
public interface IPurchaseOrderService
{
    /// <summary>Paged orders (status, dates, order number). Newest first by default.</summary>
    Task<PagedResult<PurchaseOrderDto>> SearchAsync(PurchaseOrderSearchDto orderSearch, CancellationToken cancellationToken = default);

    Task<PurchaseOrderDto> GetAsync(int purchaseOrderId, CancellationToken cancellationToken = default);

    /// <summary>New Draft order with its lines (dentists use it as a restock request with a note).</summary>
    Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderDto createOrderDto, CancellationToken cancellationToken = default);

    /// <summary>Replaces notes and lines of a Draft order (dentists: own drafts only).</summary>
    Task<PurchaseOrderDto> UpdateAsync(int purchaseOrderId, UpdatePurchaseOrderDto updateOrderDto, CancellationToken cancellationToken = default);

    /// <summary>Submit / send back / approve (admin) / cancel. Not for deliveries.</summary>
    Task<PurchaseOrderDto> ChangeStatusAsync(int purchaseOrderId, ChangePurchaseOrderStatusDto changeStatusDto, CancellationToken cancellationToken = default);

    /// <summary>Records a full or partial delivery: adds the arrived quantities to stock.</summary>
    Task<PurchaseOrderDto> ReceiveAsync(int purchaseOrderId, ReceivePurchaseOrderDto receiveDto, CancellationToken cancellationToken = default);
}

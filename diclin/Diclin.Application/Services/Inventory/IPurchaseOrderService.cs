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

    /// <summary>New Draft order with its lines.</summary>
    Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderDto createOrderDto, CancellationToken cancellationToken = default);

    /// <summary>Replaces notes and lines of a Draft order.</summary>
    Task<PurchaseOrderDto> UpdateAsync(int purchaseOrderId, UpdatePurchaseOrderDto updateOrderDto, CancellationToken cancellationToken = default);

    /// <summary>Submit / send back / approve (admin) / receive (adds stock) / cancel.</summary>
    Task<PurchaseOrderDto> ChangeStatusAsync(int purchaseOrderId, ChangePurchaseOrderStatusDto changeStatusDto, CancellationToken cancellationToken = default);
}

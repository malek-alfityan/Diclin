using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Inventory;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Material purchase orders (buying from suppliers). Separate from patient invoices.
/// Base URL: /api/v1/purchase-orders
///
/// Who: Dentists read orders and write DRAFTS with a note for the secretary (restock request); they edit own drafts only.
///      Secretary and admin do the rest; Submitted → Ordered is the admin's approval.
///
/// Endpoints:
///   GET  /                           paged orders; ?status=Draft|Submitted|Ordered|Received|Cancelled&amp;fromDate=&amp;toDate=
///                                    &amp;searchTerm=(order number)&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=  (newest first)
///   GET  /{purchaseOrderId}          one order with lines and total
///   POST /                           create a Draft order with lines → 201
///   PUT  /{purchaseOrderId}          replace notes and lines (Draft only, 422 otherwise)
///   POST /{purchaseOrderId}/status   (Secretary, Admin) Submitted | Draft (send back) | Ordered (ADMIN approval) | Cancelled
///   POST /{purchaseOrderId}/receive  (Secretary, Admin) a delivery: mode=Full (everything still expected)
///                                    or mode=Partial with lines [{purchaseOrderItemId, receivedQuantity}] (0 = not available),
///                                    closeRemaining=true closes the order without the missing items, notes = why
///
/// Workflow: Draft → Submitted → Ordered → (PartiallyReceived →)* Received. Received and Cancelled are final.
/// Each delivery writes one PurchaseReceived stock-history row per arrived line and updates the item price to the purchase price.
/// sortBy accepts: createdAt (default), status, orderNumber.
/// This controller only receives requests and returns responses; all rules are in PurchaseOrderService.
/// </summary>
// ───── Value reference ─────
// purchaseOrderId  = id of the order from the URL
// orderSearch      = status, dates, order number, page and sort from the query string
// pagedOrders      = final page of orders returned to the client
// savedOrder       = final order after the change, returned to the client
// createOrderDto   = new order form (notes + lines: item, quantity, optional unit price)
// updateOrderDto   = edited draft (notes + the full new list of lines)
// changeStatusDto  = the next status
// receiveDto       = one delivery (full/partial, quantities per line, close the rest, note)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/purchase-orders")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.StaffOnly)]
public class PurchaseOrdersController(IPurchaseOrderService purchaseOrderService) : ControllerBase
{
    /// <summary>Paged purchase orders.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<PurchaseOrderDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PurchaseOrderDto>>> Search([FromQuery] PurchaseOrderSearchDto orderSearch, CancellationToken cancellationToken)
    {
        var pagedOrders = await purchaseOrderService.SearchAsync(orderSearch, cancellationToken);
        return Ok(pagedOrders);
    }

    /// <summary>One purchase order.</summary>
    [HttpGet("{purchaseOrderId:int}")]
    [ProducesResponseType<PurchaseOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PurchaseOrderDto>> Get(int purchaseOrderId, CancellationToken cancellationToken)
    {
        var savedOrder = await purchaseOrderService.GetAsync(purchaseOrderId, cancellationToken);
        return Ok(savedOrder);
    }

    /// <summary>Creates a Draft order.</summary>
    [HttpPost]
    [ProducesResponseType<PurchaseOrderDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PurchaseOrderDto>> Create(CreatePurchaseOrderDto createOrderDto, CancellationToken cancellationToken)
    {
        var savedOrder = await purchaseOrderService.CreateAsync(createOrderDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { purchaseOrderId = savedOrder.Id }, savedOrder);
    }

    /// <summary>Edits a Draft order.</summary>
    [HttpPut("{purchaseOrderId:int}")]
    [ProducesResponseType<PurchaseOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PurchaseOrderDto>> Update(int purchaseOrderId, UpdatePurchaseOrderDto updateOrderDto, CancellationToken cancellationToken)
    {
        var savedOrder = await purchaseOrderService.UpdateAsync(purchaseOrderId, updateOrderDto, cancellationToken);
        return Ok(savedOrder);
    }

    /// <summary>Records a full or partial delivery (adds the arrived quantities to stock).</summary>
    [HttpPost("{purchaseOrderId:int}/receive")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PurchaseOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PurchaseOrderDto>> Receive(int purchaseOrderId, ReceivePurchaseOrderDto receiveDto, CancellationToken cancellationToken)
    {
        var savedOrder = await purchaseOrderService.ReceiveAsync(purchaseOrderId, receiveDto, cancellationToken);
        return Ok(savedOrder);
    }

    /// <summary>Moves the order to its next status (not deliveries).</summary>
    [HttpPost("{purchaseOrderId:int}/status")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PurchaseOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PurchaseOrderDto>> ChangeStatus(int purchaseOrderId, ChangePurchaseOrderStatusDto changeStatusDto, CancellationToken cancellationToken)
    {
        var savedOrder = await purchaseOrderService.ChangeStatusAsync(purchaseOrderId, changeStatusDto, cancellationToken);
        return Ok(savedOrder);
    }
}

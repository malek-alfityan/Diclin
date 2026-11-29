using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Material purchase orders (buying from suppliers). Separate from patient invoices. SECRETARY AND ADMIN ONLY.
/// Base URL: /api/v1/purchase-orders
///
/// Endpoints:
///   GET  /                           paged orders; ?status=Draft|Submitted|Ordered|Received|Cancelled&amp;fromDate=&amp;toDate=
///                                    &amp;searchTerm=(order number)&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=  (newest first)
///   GET  /{purchaseOrderId}          one order with lines and total
///   POST /                           create a Draft order with lines → 201
///   PUT  /{purchaseOrderId}          replace notes and lines (Draft only, 422 otherwise)
///   POST /{purchaseOrderId}/status   Submitted | Draft (send back) | Ordered (ADMIN approval) | Received (adds stock) | Cancelled
///
/// Workflow: Draft → Submitted → Ordered → Received. Received and Cancelled are final.
/// Receiving writes one PurchaseReceived stock-history row per line and updates the item price to the purchase price.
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
[ApiController]
[Route("api/v1/purchase-orders")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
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

    /// <summary>Moves the order to its next status (receiving adds stock).</summary>
    [HttpPost("{purchaseOrderId:int}/status")]
    [ProducesResponseType<PurchaseOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PurchaseOrderDto>> ChangeStatus(int purchaseOrderId, ChangePurchaseOrderStatusDto changeStatusDto, CancellationToken cancellationToken)
    {
        var savedOrder = await purchaseOrderService.ChangeStatusAsync(purchaseOrderId, changeStatusDto, cancellationToken);
        return Ok(savedOrder);
    }
}

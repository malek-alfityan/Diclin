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
/// Clinic materials in stock and their history.
/// Base URL: /api/v1/inventory
///
/// Endpoints:
///   GET  /                              (Staff)             paged stock; ?lowStockOnly=true&amp;includeInactive=&amp;searchTerm=
///                                                           &amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=
///   GET  /{inventoryItemId}             (Staff)             one item
///   POST /                              (Staff)             add an item → 201 (opening quantity = first history row).
///                                                           Dentists too (they know which materials they need).
///   PUT  /{inventoryItemId}             (Staff)             edit name/unit/minimum/price. The quantity is NOT edited here.
///                                                           isActive=false (archive) / true (restore): Secretary and Admin only.
///   POST /{inventoryItemId}/adjustments (Staff)             change stock: Usage (−), Damaged (−, reason), Adjustment (±, reason).
///                                                           Dentists too (they use the materials). Stock never goes below 0 (422).
///   GET  /movements                     (Staff)             paged stock history; ?inventoryItemId=&amp;movementType=&amp;performedByUserId=
///                                                           &amp;fromDate=&amp;toDate=  (newest first)
///
/// Every quantity change writes one StockMovement row; stock from suppliers comes from /api/v1/purchase-orders (Received).
/// sortBy accepts: items → name (default), quantity, updatedAt; movements → createdAt (default newest first), quantityChange.
/// This controller only receives requests and returns responses; all rules are in InventoryService.
/// </summary>
// ───── Value reference ─────
// inventoryItemId   = id of the stock item from the URL
// inventorySearch   = low-stock flag, include archived, search text, page and sort from the query string
// movementSearch    = item, movement type, who, dates, page and sort from the query string
// pagedItems        = final page of stock items returned to the client
// pagedMovements    = final page of stock history returned to the client
// savedItem         = final stock item after the change, returned to the client
// createItemDto     = new item form (name, unit, opening quantity, minimum, price)
// updateItemDto     = edited item (name, unit, minimum, price, active)
// adjustStockDto    = stock change (type, +/- change, reason)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/inventory")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.StaffOnly)]
public class InventoryController(IInventoryService inventoryService) : ControllerBase
{
    /// <summary>Paged stock list (or low-stock list).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<InventoryItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<InventoryItemDto>>> Search([FromQuery] InventorySearchDto inventorySearch, CancellationToken cancellationToken)
    {
        var pagedItems = await inventoryService.SearchItemsAsync(inventorySearch, cancellationToken);
        return Ok(pagedItems);
    }

    /// <summary>Paged stock history.</summary>
    [HttpGet("movements")]
    [ProducesResponseType<PagedResult<StockMovementDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<StockMovementDto>>> SearchMovements([FromQuery] StockMovementSearchDto movementSearch, CancellationToken cancellationToken)
    {
        var pagedMovements = await inventoryService.SearchMovementsAsync(movementSearch, cancellationToken);
        return Ok(pagedMovements);
    }

    /// <summary>One stock item.</summary>
    [HttpGet("{inventoryItemId:int}")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InventoryItemDto>> Get(int inventoryItemId, CancellationToken cancellationToken)
    {
        var savedItem = await inventoryService.GetItemAsync(inventoryItemId, cancellationToken);
        return Ok(savedItem);
    }

    /// <summary>Adds a stock item.</summary>
    [HttpPost]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InventoryItemDto>> Create(CreateInventoryItemDto createItemDto, CancellationToken cancellationToken)
    {
        var savedItem = await inventoryService.CreateItemAsync(createItemDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { inventoryItemId = savedItem.Id }, savedItem);
    }

    /// <summary>Edits or archives a stock item (never its quantity).</summary>
    [HttpPut("{inventoryItemId:int}")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InventoryItemDto>> Update(int inventoryItemId, UpdateInventoryItemDto updateItemDto, CancellationToken cancellationToken)
    {
        var savedItem = await inventoryService.UpdateItemAsync(inventoryItemId, updateItemDto, cancellationToken);
        return Ok(savedItem);
    }

    /// <summary>Changes the stock with one history row.</summary>
    [HttpPost("{inventoryItemId:int}/adjustments")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<InventoryItemDto>> AdjustStock(int inventoryItemId, AdjustStockDto adjustStockDto, CancellationToken cancellationToken)
    {
        var savedItem = await inventoryService.AdjustStockAsync(inventoryItemId, adjustStockDto, cancellationToken);
        return Ok(savedItem);
    }
}

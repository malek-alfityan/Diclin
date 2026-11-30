using Diclin.Api.Security;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Clinic services and prices (price list). The dentist picks from it when recording a visit or a plan.
/// Base URL: /api/v1/services
///
/// Endpoints:
///   GET  /?includeInactive=false   (Staff)  services ordered by name (small list, not paged)
///   GET  /{serviceId}              (Staff)  one service
///   POST /                         (Admin)  add a service → 201 (unique name, 409)
///   PUT  /{serviceId}              (Admin)  edit name/price, or IsActive=false to stop offering it
///
/// Services are never deleted, and a new price never changes old invoices (each line keeps its price).
/// This controller only receives requests and returns responses; all rules are in ServiceCatalogService.
/// </summary>
// ───── Value reference ─────
// serviceId         = id of the service from the URL
// includeInactive   = true → also list services that are turned off
// services          = final list of services returned to the client
// savedService      = final service after saving, returned to the client
// createServiceDto  = new service form (name, description, price)
// updateServiceDto  = edited service (name, description, price, active)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/services")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.StaffOnly)]
public class ServicesController(IServiceCatalogService serviceCatalogService) : ControllerBase
{
    /// <summary>Price list.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ServiceDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ServiceDto>>> List([FromQuery] bool includeInactive, CancellationToken cancellationToken)
    {
        var services = await serviceCatalogService.ListAsync(includeInactive, cancellationToken);
        return Ok(services);
    }

    /// <summary>One service.</summary>
    [HttpGet("{serviceId:int}")]
    [ProducesResponseType<ServiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServiceDto>> Get(int serviceId, CancellationToken cancellationToken)
    {
        var savedService = await serviceCatalogService.GetByIdAsync(serviceId, cancellationToken);
        return Ok(savedService);
    }

    /// <summary>Adds a service.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<ServiceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ServiceDto>> Create(CreateServiceDto createServiceDto, CancellationToken cancellationToken)
    {
        var savedService = await serviceCatalogService.CreateAsync(createServiceDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { serviceId = savedService.Id }, savedService);
    }

    /// <summary>Edits a service or turns it off.</summary>
    [HttpPut("{serviceId:int}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<ServiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ServiceDto>> Update(int serviceId, UpdateServiceDto updateServiceDto, CancellationToken cancellationToken)
    {
        var savedService = await serviceCatalogService.UpdateAsync(serviceId, updateServiceDto, cancellationToken);
        return Ok(savedService);
    }
}

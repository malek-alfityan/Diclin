using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Billing;

/// <summary>
/// Clinic services and their prices (the price list). Implemented by ServiceCatalogService.
/// Used by: ServicesController (Diclin.Api); the dentist picks from it when recording a visit.
/// </summary>
public interface IServiceCatalogService
{
    /// <summary>Services ordered by name. Inactive ones only when <paramref name="includeInactive"/> is true.</summary>
    Task<IReadOnlyList<ServiceDto>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default);

    Task<ServiceDto> GetByIdAsync(int serviceId, CancellationToken cancellationToken = default);

    /// <summary>Admin adds a service. Names are unique.</summary>
    Task<ServiceDto> CreateAsync(CreateServiceDto createServiceDto, CancellationToken cancellationToken = default);

    /// <summary>Admin edits name, price or turns the service off. Old invoices keep their own prices.</summary>
    Task<ServiceDto> UpdateAsync(int serviceId, UpdateServiceDto updateServiceDto, CancellationToken cancellationToken = default);
}

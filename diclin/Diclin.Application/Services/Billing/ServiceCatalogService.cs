using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Billing;

/// <summary>
/// Price list rules.
/// Used by: ServicesController through IServiceCatalogService.
/// Rules:
///   - Staff read the list; only the admin adds or edits services.
///   - Service names are unique (case-insensitive in SQL Server) → 409.
///   - Services are never deleted (old invoice lines point to them): IsActive = false hides them from new visits and plans.
///   - Changing a price never changes old invoices: each invoice line keeps its own copy of the price.
/// The list is small (tens of rows), so it is not paged.
/// </summary>
// ───── Value reference ─────
// includeInactive  = true → also return services that are turned off (admin price-list page)
// savedService     = the Service row after saving (returned to the client as ServiceDto)
public class ServiceCatalogService(
    IGenericRepository<Service> serviceRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<ServiceCatalogService> logger) : IServiceCatalogService
{
    public async Task<IReadOnlyList<ServiceDto>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default)
    {
        var services = await serviceRepository.ListAsync(includeInactive ? null : s => s.IsActive, cancellationToken);
        return services.OrderBy(s => s.Name).Select(mapper.Map<ServiceDto>).ToList();
    }

    public async Task<ServiceDto> GetByIdAsync(int serviceId, CancellationToken cancellationToken = default)
        => mapper.Map<ServiceDto>(await LoadAsync(serviceId, cancellationToken));

    public async Task<ServiceDto> CreateAsync(CreateServiceDto createServiceDto, CancellationToken cancellationToken = default)
    {
        var serviceName = createServiceDto.Name.Trim();
        await EnsureNameIsFreeAsync(serviceName, exceptServiceId: null, cancellationToken);

        var savedService = mapper.Map<Service>(createServiceDto);
        savedService.Name = serviceName;
        savedService.IsActive = true;

        await serviceRepository.AddAsync(savedService, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Service {ServiceId} ({ServiceName}) created by admin {AdminUserId}", savedService.Id, serviceName, currentUser.UserId);
        return mapper.Map<ServiceDto>(savedService);
    }

    public async Task<ServiceDto> UpdateAsync(int serviceId, UpdateServiceDto updateServiceDto, CancellationToken cancellationToken = default)
    {
        var savedService = await LoadAsync(serviceId, cancellationToken);
        var serviceName = updateServiceDto.Name.Trim();
        await EnsureNameIsFreeAsync(serviceName, exceptServiceId: serviceId, cancellationToken);

        var oldPrice = savedService.Price;
        mapper.Map(updateServiceDto, savedService);
        savedService.Name = serviceName;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Service {ServiceId} edited by admin {AdminUserId} (price {OldPrice} → {NewPrice}, active {IsActive})",
            serviceId, currentUser.UserId, oldPrice, savedService.Price, savedService.IsActive);
        return mapper.Map<ServiceDto>(savedService);
    }

    private async Task<Service> LoadAsync(int serviceId, CancellationToken cancellationToken)
        => await serviceRepository.GetByIdAsync(serviceId, cancellationToken)
           ?? throw new NotFoundException(nameof(Service), serviceId);

    private async Task EnsureNameIsFreeAsync(string serviceName, int? exceptServiceId, CancellationToken cancellationToken)
    {
        if (await serviceRepository.ExistsAsync(s => s.Name == serviceName && s.Id != exceptServiceId, cancellationToken))
            throw new ConflictException("A service with this name already exists.");
    }
}

using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Purchase order queries: one order with its lines and their stock items.
/// Used by: PurchaseOrderService (through IPurchaseOrderRepository).
/// </summary>
public class PurchaseOrderRepository(ClinicDbContext dbContext) : GenericRepository<PurchaseOrder>(dbContext), IPurchaseOrderRepository
{
    public Task<PurchaseOrder?> GetDetailsAsync(int purchaseOrderId, bool forUpdate = false, CancellationToken cancellationToken = default)
    {
        var ordersQuery = forUpdate ? EntitySet.AsQueryable() : EntitySet.AsNoTracking();
        return ordersQuery
            .Include(o => o.CreatedByUser)
            .Include(o => o.Items).ThenInclude(line => line.InventoryItem)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == purchaseOrderId, cancellationToken);
    }
}

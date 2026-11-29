using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Purchase order queries. Implemented in Infrastructure (PurchaseOrderRepository).
/// Used by: PurchaseOrderService. Stock items and movements use the generic repository.
/// </summary>
public interface IPurchaseOrderRepository : IGenericRepository<PurchaseOrder>
{
    /// <summary>
    /// Order with its creator and lines (+ inventory items).
    /// <paramref name="forUpdate"/> = true keeps it tracked (lines, items and stock can be changed and saved). Null when not found.
    /// </summary>
    Task<PurchaseOrder?> GetDetailsAsync(int purchaseOrderId, bool forUpdate = false, CancellationToken cancellationToken = default);
}

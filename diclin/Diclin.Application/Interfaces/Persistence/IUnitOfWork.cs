namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Saves all pending changes from every repository in one database transaction.
/// Used by: Application services, once at the end of each write operation.
/// Used for: Making sure related changes (e.g. invoice + invoice items) are saved together or not at all.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Writes all pending inserts/updates/deletes. Returns the number of affected rows.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="operation"/> inside an explicit transaction (commit on success, rollback on error).
    /// Use only when one action needs several SaveChangesAsync calls (e.g. generating numbers from saved ids).
    /// </summary>
    Task ExecuteInTransactionAsync(Func<Task> operation, CancellationToken cancellationToken = default);
}

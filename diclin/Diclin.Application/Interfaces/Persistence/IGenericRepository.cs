using System.Linq.Expressions;
using Diclin.Application.Common.Paging;
using Diclin.Domain.Common;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Common data operations for any entity. Implemented by GenericRepository in Diclin.Infrastructure.
/// Used by: Application services (never by controllers).
/// Used for: Reading and changing data without the services knowing about EF Core or SQL Server.
/// Changes (Add/Update/Remove) are written to the database only when IUnitOfWork.SaveChangesAsync is called.
/// Module-specific queries (complex joins, reports) go in a module repository that extends this interface.
/// </summary>
public interface IGenericRepository<TEntity> where TEntity : BaseEntity
{
    /// <summary>Finds one row by primary key, or null. Tracked, so it can be edited and saved.</summary>
    Task<TEntity?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Finds one row by primary key with related data, or null. Tracked.</summary>
    Task<TEntity?> GetByIdAsync(int id, CancellationToken cancellationToken, params Expression<Func<TEntity, object>>[] includes);

    /// <summary>First row that matches the condition, or null. Tracked.</summary>
    Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

    /// <summary>All rows that match the condition (read-only). Use only for small lists; use GetPagedAsync for big ones.</summary>
    Task<IReadOnlyList<TEntity>> ListAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    /// <summary>One page of rows using the filter, sort and includes in <paramref name="pagedQuery"/>.</summary>
    Task<PagedResult<TEntity>> GetPagedAsync(PagedQuery<TEntity> pagedQuery, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

    Task<int> CountAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    /// <summary>Marks a new row for insert.</summary>
    Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>Marks an existing row as changed.</summary>
    void Update(TEntity entity);

    /// <summary>Marks a row for delete.</summary>
    void Remove(TEntity entity);
}

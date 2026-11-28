using System.Linq.Expressions;
using Diclin.Application.Common.Paging;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Common;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// EF Core implementation of IGenericRepository for any entity.
/// Used by: Registered in DependencyInjection.AddInfrastructure; injected into services as IGenericRepository&lt;T&gt;.
/// Used for: Reading and staging changes on ClinicDbContext. Saving happens in UnitOfWork.
/// Module repositories inherit this class to add their own queries.
/// </summary>
public class GenericRepository<TEntity>(ClinicDbContext dbContext) : IGenericRepository<TEntity>
    where TEntity : BaseEntity
{
    protected readonly ClinicDbContext DbContext = dbContext;

    /// <summary>The table of this entity.</summary>
    protected DbSet<TEntity> EntitySet => DbContext.Set<TEntity>();

    public Task<TEntity?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => EntitySet.FirstOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<TEntity?> GetByIdAsync(int id, CancellationToken cancellationToken, params Expression<Func<TEntity, object>>[] includes)
        => ApplyIncludes(EntitySet, includes).FirstOrDefaultAsync(entity => entity.Id == id, cancellationToken);

    public Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => EntitySet.FirstOrDefaultAsync(predicate, cancellationToken);

    public async Task<IReadOnlyList<TEntity>> ListAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default)
    {
        IQueryable<TEntity> query = EntitySet.AsNoTracking();
        if (predicate is not null)
            query = query.Where(predicate);

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<PagedResult<TEntity>> GetPagedAsync(PagedQuery<TEntity> pagedQuery, CancellationToken cancellationToken = default)
    {
        // filteredQuery = rows that match the filter (before sorting and paging)
        IQueryable<TEntity> filteredQuery = pagedQuery.AsNoTracking ? EntitySet.AsNoTracking() : EntitySet;
        if (pagedQuery.Filter is not null)
            filteredQuery = filteredQuery.Where(pagedQuery.Filter);

        // totalCount = number of matching rows across all pages
        var totalCount = await filteredQuery.CountAsync(cancellationToken);

        // Sort is required for stable paging; default is by Id
        var sortedQuery = pagedQuery.OrderBy is not null
            ? pagedQuery.OrderBy(filteredQuery)
            : filteredQuery.OrderBy(entity => entity.Id);

        // pageRows = only the rows of the requested page, with their related data
        var pageRows = await ApplyIncludes(sortedQuery, pagedQuery.Includes)
            .Skip((pagedQuery.PageNumber - 1) * pagedQuery.PageSize)
            .Take(pagedQuery.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<TEntity>(pageRows, totalCount, pagedQuery.PageNumber, pagedQuery.PageSize);
    }

    public Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        => EntitySet.AnyAsync(predicate, cancellationToken);

    public Task<int> CountAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default)
        => predicate is null
            ? EntitySet.CountAsync(cancellationToken)
            : EntitySet.CountAsync(predicate, cancellationToken);

    public async Task AddAsync(TEntity entity, CancellationToken cancellationToken = default)
        => await EntitySet.AddAsync(entity, cancellationToken);

    public void Update(TEntity entity) => EntitySet.Update(entity);

    public void Remove(TEntity entity) => EntitySet.Remove(entity);

    /// <summary>Adds Include(...) for each related entity requested.</summary>
    protected static IQueryable<TEntity> ApplyIncludes(IQueryable<TEntity> query, IEnumerable<Expression<Func<TEntity, object>>> includes)
        => includes.Aggregate(query, (currentQuery, include) => currentQuery.Include(include));
}

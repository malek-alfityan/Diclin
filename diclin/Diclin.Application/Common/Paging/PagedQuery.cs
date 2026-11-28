using System.Linq.Expressions;

namespace Diclin.Application.Common.Paging;

/// <summary>
/// Describes a paged database query without depending on EF Core: filter, sort, related data and page.
/// Used by: Services build it; IGenericRepository.GetPagedAsync runs it.
/// Used for: Keeping query rules (search, filters, sort) in the Application layer and the EF code in Infrastructure.
/// </summary>
/// <example>
/// var appointmentsQuery = new PagedQuery&lt;Appointment&gt;(filter)
/// {
///     Filter  = a => filter.Status == null || a.Status == filter.Status,
///     OrderBy = q => q.OrderByDescending(a => a.Date),
/// };
/// appointmentsQuery.Includes.Add(a => a.Patient);
/// </example>
public class PagedQuery<TEntity>
{
    public PagedQuery(PagingParams paging)
    {
        PageNumber = paging.PageNumber;
        PageSize = paging.PageSize;
    }

    public int PageNumber { get; }
    public int PageSize { get; }

    /// <summary>Rows to keep (filters + search). Null = all rows.</summary>
    public Expression<Func<TEntity, bool>>? Filter { get; set; }

    /// <summary>Sort order. Required for stable paging; repositories fall back to Id when it is null.</summary>
    public Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? OrderBy { get; set; }

    /// <summary>Related entities to load with each row (e.g. a => a.Patient).</summary>
    public List<Expression<Func<TEntity, object>>> Includes { get; } = [];

    /// <summary>true (default) for read-only lists: faster, entities are not tracked for saving.</summary>
    public bool AsNoTracking { get; set; } = true;
}

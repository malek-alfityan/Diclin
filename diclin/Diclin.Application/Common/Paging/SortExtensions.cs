using System.Linq.Expressions;

namespace Diclin.Application.Common.Paging;

/// <summary>
/// Turns the client's SortBy text into a safe OrderBy, using only the sort keys a module allows.
/// Used by: Services when building a PagedQuery.
/// Used for: Sorting by name without letting the client sort by any column it likes.
/// </summary>
/// <example>
/// var allowedSorts = new Dictionary&lt;string, Expression&lt;Func&lt;Patient, object&gt;&gt;&gt;(StringComparer.OrdinalIgnoreCase)
/// {
///     ["name"] = p => p.User.FirstName,
///     ["dateOfBirth"] = p => p.DateOfBirth,
/// };
/// query.OrderBy = allowedSorts.ToOrderBy(paging, defaultSort: p => p.Id);
/// </example>
public static class SortExtensions
{
    public static Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> ToOrderBy<TEntity>(
        this IReadOnlyDictionary<string, Expression<Func<TEntity, object>>> allowedSorts,
        PagingParams paging,
        Expression<Func<TEntity, object>> defaultSort)
    {
        // selectedSort = the sort key chosen by the client, or the default when missing/unknown
        var selectedSort = paging.SortBy is not null && allowedSorts.TryGetValue(paging.SortBy, out var requestedSort)
            ? requestedSort
            : defaultSort;

        return paging.SortDescending
            ? query => query.OrderByDescending(selectedSort)
            : query => query.OrderBy(selectedSort);
    }
}

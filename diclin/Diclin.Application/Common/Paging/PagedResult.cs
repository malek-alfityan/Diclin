namespace Diclin.Application.Common.Paging;

/// <summary>
/// One page of results plus the numbers the client needs to draw a pager.
/// Used by: Repositories (page of entities) and services (page of DTOs) → returned by list endpoints.
/// Used for: A single, consistent response shape for every paged list.
/// </summary>
public class PagedResult<T>
{
    /// <summary>Rows of the current page.</summary>
    public IReadOnlyList<T> Items { get; init; } = [];

    /// <summary>Current page, starting from 1.</summary>
    public int PageNumber { get; init; }

    /// <summary>Rows per page that was requested.</summary>
    public int PageSize { get; init; }

    /// <summary>Number of rows that match the filter across all pages.</summary>
    public int TotalCount { get; init; }

    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;

    public PagedResult() { }

    public PagedResult(IReadOnlyList<T> items, int totalCount, int pageNumber, int pageSize)
    {
        Items = items;
        TotalCount = totalCount;
        PageNumber = pageNumber;
        PageSize = pageSize;
    }

    /// <summary>
    /// Converts the rows (e.g. entities → DTOs) while keeping the paging numbers.
    /// Example: pagedAppointments.Map(a => mapper.Map&lt;AppointmentDto&gt;(a)).
    /// </summary>
    public PagedResult<TResult> Map<TResult>(Func<T, TResult> convertRow)
        => new(Items.Select(convertRow).ToList(), TotalCount, PageNumber, PageSize);
}

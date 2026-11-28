namespace Diclin.Application.Common.Paging;

/// <summary>
/// Paging, search and sort options sent by the client in the query string
/// (e.g. ?pageNumber=2&amp;pageSize=20&amp;searchTerm=ahmad&amp;sortBy=date&amp;sortDescending=true).
/// Used by: Every list endpoint; module filter DTOs inherit it (AppointmentFilterDto, PatientSearchDto...).
/// Used for: Returning large lists one page at a time instead of loading all rows.
/// </summary>
public class PagingParams
{
    /// <summary>Largest page a client may request, to protect the server from huge queries.</summary>
    public const int MaxPageSize = 50;

    /// <summary>Page size used when the client does not send one.</summary>
    public const int DefaultPageSize = 10;

    private int _pageNumber = 1;
    private int _pageSize = DefaultPageSize;

    /// <summary>Requested page, starting from 1. Values below 1 become 1.</summary>
    public int PageNumber
    {
        get => _pageNumber;
        set => _pageNumber = value < 1 ? 1 : value;
    }

    /// <summary>Rows per page, between 1 and <see cref="MaxPageSize"/>.</summary>
    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value < 1 ? DefaultPageSize : Math.Min(value, MaxPageSize);
    }

    /// <summary>Free text search; each module decides which fields it searches (name, phone...).</summary>
    public string? SearchTerm { get; set; }

    /// <summary>Field to sort by; each module lists the names it accepts. Unknown names fall back to the default sort.</summary>
    public string? SortBy { get; set; }

    /// <summary>true = Z→A / newest first.</summary>
    public bool SortDescending { get; set; }

    /// <summary>Number of rows to skip before the requested page.</summary>
    public int SkipCount => (PageNumber - 1) * PageSize;
}

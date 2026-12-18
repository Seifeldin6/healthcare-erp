namespace Erp.SharedKernel.Pagination;

// Query paging where both values may be left out (bound with [AsParameters]; PagedRequest makes them required).
// Defaults: page 1 of 20.
public sealed class OptionalPaging
{
    public const int DefaultPageSize = 20;

    public int? PageNumber { get; set; }
    public int? PageSize { get; set; }

    public static implicit operator PagedRequest(OptionalPaging paging)
        => new() { PageNumber = paging.PageNumber ?? 1, PageSize = paging.PageSize ?? DefaultPageSize };
}

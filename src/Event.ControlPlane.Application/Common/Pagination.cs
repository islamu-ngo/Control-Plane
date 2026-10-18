// ABOUTME: Defines bounded one-based paging requests and immutable paginated application results.
// ABOUTME: Rejects invalid page inputs before persistence adapters compose queries.

namespace Event.ControlPlane.Application.Common;

public sealed record PageRequest
{
    public const int DefaultPageNumber = 1;
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 100;

    public PageRequest(int pageNumber = DefaultPageNumber, int pageSize = DefaultPageSize)
    {
        if (pageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page numbers are one-based.");
        }

        if (pageSize is < 1 or > MaximumPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                $"Page size must be between 1 and {MaximumPageSize}.");
        }

        long offset = (long)(pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageNumber),
                "The requested page is outside the supported result range.");
        }

        PageNumber = pageNumber;
        PageSize = pageSize;
        Offset = (int)offset;
    }

    public int PageNumber { get; }
    public int PageSize { get; }
    public int Offset { get; }
}

public sealed record PaginatedResult<T>
{
    public PaginatedResult(IReadOnlyList<T> items, int pageNumber, int pageSize, long totalCount)
    {
        ArgumentNullException.ThrowIfNull(items);
        _ = new PageRequest(pageNumber, pageSize);
        if (items.Count > pageSize)
        {
            throw new ArgumentException("The page contains more items than its declared page size.", nameof(items));
        }

        if (totalCount < items.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(totalCount));
        }

        Items = [.. items];
        PageNumber = pageNumber;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<T> Items { get; }
    public int PageNumber { get; }
    public int PageSize { get; }
    public long TotalCount { get; }
    public long TotalPages => TotalCount == 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;
}

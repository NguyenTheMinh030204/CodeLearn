namespace CodeLearn.Shared.Models;

public sealed record PaginatedResult<T>(
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize,
    int TotalPages)
{
    public static PaginatedResult<T> Create(IReadOnlyList<T> items, int total, int page, int pageSize)
    {
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        return new PaginatedResult<T>(items, total, page, pageSize, totalPages);
    }
}

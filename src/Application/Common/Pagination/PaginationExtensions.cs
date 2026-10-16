using System.Linq.Expressions;
using ValidationException = BHMS_Backend.Application.Common.Exceptions.ValidationException;

namespace BHMS_Backend.Application.Common.Pagination;

public static class PaginationExtensions
{
    /// <summary>
    /// Pages an already scoped, filtered, and deterministically ordered query.
    /// Count and items are separate reads and do not provide a transaction snapshot.
    /// </summary>
    public static async Task<PagedResult<TItem>> ToPagedResultAsync<TSource, TItem>(
        this IOrderedQueryable<TSource> query,
        IPagedRequest request,
        Expression<Func<TSource, TItem>> projection,
        CancellationToken cancellationToken = default)
    {
        // Snapshot the values so validation and execution always use the same paging parameters.
        var page = new PageRequest(request.Page, request.PageSize);
        var validation = await new PageRequestValidator<PageRequest>().ValidateAsync(page, cancellationToken);
        if (!validation.IsValid)
        {
            throw new ValidationException(validation.Errors);
        }

        long offset = ((long)page.Page - 1) * page.PageSize;
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip(checked((int)offset))
            .Take(page.PageSize)
            .Select(projection)
            .ToListAsync(cancellationToken);

        return new PagedResult<TItem>(items, totalCount, page.Page, page.PageSize);
    }
}

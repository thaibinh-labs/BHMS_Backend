using System.Linq.Expressions;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Pagination;

public static class PaginationExtensions
{
    /// <summary>
    /// Pages an already scoped, filtered, and deterministically ordered query.
    /// Count and items are separate reads and do not provide a transaction snapshot.
    /// </summary>
    public static Task<Result<PagedResult<TItem>>> ToPagedResultAsync<TSource, TItem>(
        this IOrderedQueryable<TSource> query,
        IPagedRequest request,
        Expression<Func<TSource, TItem>> projection,
        CancellationToken cancellationToken = default
    ) => ToPagedResultCoreAsync(query, request, page => page.Select(projection), cancellationToken);

    /// <summary>
    /// Pages an already scoped, filtered, and deterministically ordered query, then projects using AutoMapper.
    /// Count and items are separate reads and do not provide a transaction snapshot.
    /// </summary>
    public static Task<Result<PagedResult<TItem>>> ToPagedResultAsync<TSource, TItem>(
        this IOrderedQueryable<TSource> query,
        IPagedRequest request,
        AutoMapper.IConfigurationProvider configuration,
        CancellationToken cancellationToken = default
    ) =>
        ToPagedResultCoreAsync(
            query,
            request,
            page => page.ProjectTo<TItem>(configuration),
            cancellationToken
        );

    private static async Task<Result<PagedResult<TItem>>> ToPagedResultCoreAsync<TSource, TItem>(
        IOrderedQueryable<TSource> query,
        IPagedRequest request,
        Func<IQueryable<TSource>, IQueryable<TItem>> project,
        CancellationToken cancellationToken
    )
    {
        // Snapshot the values so validation and execution always use the same paging parameters.
        var page = new PageRequest(request.Page, request.PageSize);
        var validation = await new PageRequestValidator<PageRequest>().ValidateAsync(
            page,
            cancellationToken
        );
        if (!validation.IsValid)
        {
            return Result<PagedResult<TItem>>.Failure(
                new ApplicationError(
                    ApplicationErrorKind.Validation,
                    fieldErrors: validation
                        .Errors.GroupBy(failure => failure.PropertyName)
                        .ToDictionary(
                            group => group.Key,
                            group => group.Select(failure => failure.ErrorMessage).ToArray()
                        )
                )
            );
        }

        long offset = ((long)page.Page - 1) * page.PageSize;
        var totalCount = await query.CountAsync(cancellationToken);
        var pageQuery = query.Skip(checked((int)offset)).Take(page.PageSize);
        var items = await project(pageQuery).ToListAsync(cancellationToken);

        return Result<PagedResult<TItem>>.Success(
            new PagedResult<TItem>(items, totalCount, page.Page, page.PageSize)
        );
    }
}

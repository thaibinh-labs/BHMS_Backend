using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Pagination;

public abstract record PagedQuery<TItem> : IRequest<Result<PagedResult<TItem>>>, IPagedRequest
{
    public int Page { get; init; } = PaginationDefaults.Page;

    public int PageSize { get; init; } = PaginationDefaults.PageSize;
}

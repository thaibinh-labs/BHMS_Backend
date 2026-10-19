namespace BHMS_Backend.Application.Common.Pagination;

public sealed record PageRequest(
    int Page = PaginationDefaults.Page,
    int PageSize = PaginationDefaults.PageSize
) : IPagedRequest;

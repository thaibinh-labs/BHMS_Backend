namespace BHMS_Backend.Application.Common.Pagination;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items, 
    int TotalCount, 
    int Page, 
    int PageSize);

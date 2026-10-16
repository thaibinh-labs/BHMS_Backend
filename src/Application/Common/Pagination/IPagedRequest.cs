namespace BHMS_Backend.Application.Common.Pagination;

public interface IPagedRequest
{
    int Page { get; }
    int PageSize { get; }
}

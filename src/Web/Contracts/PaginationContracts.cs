namespace BHMS_Backend.Web.Contracts;

public sealed record PageResponse<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize
);

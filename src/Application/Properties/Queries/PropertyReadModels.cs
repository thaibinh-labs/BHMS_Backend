namespace BHMS_Backend.Application.Properties.Queries;

public sealed record PropertyDto(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version);

public sealed record PropertyPage(
    IReadOnlyList<PropertyDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Queries.GetProperties;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.PropertyCollection)]
public sealed record GetPropertiesQuery(string? Search, string? Status, int Page = 1, int PageSize = 20)
    : IRequest<PropertyPage>;

public sealed record PropertyListItem(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version);

public sealed record PropertyPage(
    IReadOnlyList<PropertyListItem> Items,
    int TotalCount,
    int Page,
    int PageSize);

using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Queries.GetProperties;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.PropertyCollection)]
public sealed record GetPropertiesQuery(
    string? Search = null,
    string? Status = null)
    : PagedQuery<PropertyListItem>;

public sealed record PropertyListItem(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version);

using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetBuildingsQuery(
    Guid PropertyId,
    string? Search = null,
    string? Status = null)
    : PagedQuery<BuildingDto>, IPropertyRequest;

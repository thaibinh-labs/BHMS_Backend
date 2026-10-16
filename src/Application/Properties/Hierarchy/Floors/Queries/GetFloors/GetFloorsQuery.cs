using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetFloorsQuery(
    Guid PropertyId,
    Guid BuildingId,
    string? Search = null,
    string? Status = null)
    : PagedQuery<FloorDto>, IPropertyRequest;

using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetBuildingsQuery(
    Guid PropertyId, string? Search = null, string? Status = null, int Page = 1, int PageSize = 20)
    : IRequest<HierarchyPage<BuildingDto>>, IPropertyRequest;

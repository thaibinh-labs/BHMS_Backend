using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetBuildingQuery(Guid PropertyId, Guid BuildingId)
    : IRequest<Result<BuildingDto>>,
        IPropertyRequest;

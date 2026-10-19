using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloor;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetFloorQuery(Guid PropertyId, Guid BuildingId, Guid FloorId)
    : IRequest<Result<FloorDto>>,
        IPropertyRequest;

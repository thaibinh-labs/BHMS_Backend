using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

[Audited(AuditAction.UpdateFloor)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdateFloorCommand(
    Guid PropertyId,
    Guid BuildingId,
    Guid FloorId,
    string Name,
    int? DisplayOrder,
    uint Version
) : IRequest<Result<FloorDto>>, IPropertyRequest, ITransactionalRequest;

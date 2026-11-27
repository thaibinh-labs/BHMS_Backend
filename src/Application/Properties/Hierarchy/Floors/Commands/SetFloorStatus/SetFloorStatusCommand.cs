using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;

[Audited(AuditAction.DeactivateFloor, Reactivation = AuditAction.ReactivateFloor)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetFloorStatusCommand(
    Guid PropertyId,
    Guid BuildingId,
    Guid FloorId,
    bool Reactivate,
    string Reason,
    uint Version
) : IRequest<Result<FloorDto>>, IPropertyRequest, ITransactionalRequest;

using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

[Audited(AuditAction.DeactivateBuilding, Reactivation = AuditAction.ReactivateBuilding)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetBuildingStatusCommand(
    Guid PropertyId,
    Guid BuildingId,
    bool Reactivate,
    string Reason,
    uint Version
) : IRequest<Result<BuildingDto>>, IPropertyRequest, ITransactionalRequest;

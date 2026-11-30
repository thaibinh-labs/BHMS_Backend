using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;

[Audited(AuditAction.UpdateBuilding)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdateBuildingCommand(
    Guid PropertyId,
    Guid BuildingId,
    string Name,
    uint Version
) : IRequest<Result<BuildingDto>>, IPropertyRequest, ITransactionalRequest;

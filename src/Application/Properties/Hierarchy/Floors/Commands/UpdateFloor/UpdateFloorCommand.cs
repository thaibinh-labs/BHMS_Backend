using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdateFloorCommand(
    Guid PropertyId,
    Guid BuildingId,
    Guid FloorId,
    string Name,
    int? DisplayOrder,
    uint Version
) : IRequest<Result<FloorDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        FloorAuditDefinitions.For(Common.Auditing.AuditAction.UpdateFloor);

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => FloorId;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;
}

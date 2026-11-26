using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdateBuildingCommand(
    Guid PropertyId,
    Guid BuildingId,
    string Name,
    uint Version
) : IRequest<Result<BuildingDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        BuildingAuditDefinitions.For(Common.Auditing.AuditAction.UpdateBuilding);

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => BuildingId;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;
}

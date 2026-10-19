using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateBuildingCommand(Guid PropertyId, string Code, string Name)
    : IRequest<Result<BuildingDto>>,
        IPropertyRequest,
        IAuditedRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        BuildingAuditDefinitions.For(Common.Auditing.AuditAction.CreateBuilding);

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => null;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;
}

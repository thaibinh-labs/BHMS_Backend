using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateBuildingCommand(Guid PropertyId, string Code, string Name) : IRequest<BuildingDto>, IPropertyRequest, IAuditedRequest
{
    public string AuditAction => Common.Auditing.AuditAction.CreateBuilding;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Building;
    public Guid? AuditResourceId => null;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

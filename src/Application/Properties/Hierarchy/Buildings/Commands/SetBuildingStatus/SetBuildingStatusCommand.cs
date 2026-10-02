using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetBuildingStatusCommand(Guid PropertyId, Guid BuildingId, bool Reactivate, string Reason, uint Version) : IRequest<BuildingDto>, IPropertyRequest, IAuditedRequest
{
    public string AuditAction => Reactivate ? Common.Auditing.AuditAction.ReactivateBuilding : Common.Auditing.AuditAction.DeactivateBuilding;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Building;
    public Guid? AuditResourceId => BuildingId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

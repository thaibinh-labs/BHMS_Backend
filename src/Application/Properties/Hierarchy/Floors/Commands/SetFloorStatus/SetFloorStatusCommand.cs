using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetFloorStatusCommand(Guid PropertyId, Guid BuildingId, Guid FloorId, bool Reactivate, string Reason, uint Version) : IRequest<FloorDto>, IPropertyRequest, IAuditedRequest
{
    public string AuditAction => Reactivate ? Common.Auditing.AuditAction.ReactivateFloor : Common.Auditing.AuditAction.DeactivateFloor;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Floor;
    public Guid? AuditResourceId => FloorId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

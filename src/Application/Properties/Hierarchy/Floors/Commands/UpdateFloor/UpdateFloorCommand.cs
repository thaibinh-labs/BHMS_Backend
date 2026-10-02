using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdateFloorCommand(Guid PropertyId, Guid BuildingId, Guid FloorId, string Name, int? DisplayOrder, uint Version) : IRequest<FloorDto>, IPropertyRequest, IAuditedRequest
{
    public string AuditAction => Common.Auditing.AuditAction.UpdateFloor;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Floor;
    public Guid? AuditResourceId => FloorId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

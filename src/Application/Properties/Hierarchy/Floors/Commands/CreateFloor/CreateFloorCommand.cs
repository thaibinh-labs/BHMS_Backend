using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateFloorCommand(Guid PropertyId, Guid BuildingId, string Code, string Name, int? DisplayOrder) : IRequest<FloorDto>, IPropertyRequest, IAuditedRequest
{
    public string AuditAction => Common.Auditing.AuditAction.CreateFloor;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Floor;
    public Guid? AuditResourceId => null;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

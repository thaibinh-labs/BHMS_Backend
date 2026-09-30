using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdatePropertyCommand(
    Guid PropertyId,
    string Name,
    string? Address,
    string? Description,
    uint Version) : IRequest<CreatePropertyResult>, IAuditedRequest, IPropertyRequest
{
    public string AuditAction => Common.Auditing.AuditAction.UpdateProperty;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Property;
    public Guid? AuditResourceId => PropertyId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

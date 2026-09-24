using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

[Authorize(Capabilities.PropertyCreate)]
public sealed record CreatePropertyCommand(
    string Code,
    string Name,
    string? Address,
    string? Description) : IRequest<CreatePropertyResult>, IAuditedRequest
{
    public string AuditAction => Common.Auditing.AuditAction.CreateProperty;

    public string AuditResourceType => Common.Auditing.AuditResourceType.Property;

    public Guid? AuditResourceId => null;

    public Guid? AuditPropertyId => null;

    public string? AuditWorkflowReference => null;
}

public sealed record CreatePropertyResult(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version);

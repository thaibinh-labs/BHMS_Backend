using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

[Authorize(Capabilities.PropertyCreate)]
public sealed record CreatePropertyCommand(
    string Code,
    string Name,
    string? Address,
    string? Description) : IRequest<CreatePropertyResult>, IAuditedRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation => PropertyAuditDefinitions.For(Common.Auditing.AuditAction.CreateProperty);

    public string AuditResourceType => AuditOperation.ResourceType;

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

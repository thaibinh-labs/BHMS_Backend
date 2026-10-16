using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;

namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

[Authorize(Capabilities.PropertyCreate)]
public sealed record SetPropertyStatusCommand(
    Guid PropertyId,
    bool Reactivate,
    string Reason,
    uint Version) : IRequest<PropertyStatusResult>, IAuditedRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        PropertyAuditDefinitions.For(Reactivate
            ? Common.Auditing.AuditAction.ReactivateProperty
            : Common.Auditing.AuditAction.DeactivateProperty);

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => PropertyId;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;
}

public sealed record PropertyStatusResult(
    Guid Id,
    string Code,
    string Status,
    uint Version);

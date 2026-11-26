using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;

namespace BHMS_Backend.Application.Tenants.Commands.RemoveTenantAttachment;

/// <summary>Removes the file of one side and deletes it from storage.</summary>
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record RemoveTenantAttachmentCommand(
    Guid PropertyId,
    Guid TenantId,
    string Side,
    uint Version
)
    : IRequest<Result<TenantUpdatedDto>>,
        IConditionalPropertyCapabilities,
        IAuditedRequest,
        ITransactionalRequest
{
    // Files are identity documents: removing one needs sensitive read as well.
    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        [Capabilities.TenantSensitiveRead];

    public AuditOperationDefinition AuditOperation => TenantAuditDefinitions.RemoveAttachment;
    public Guid? AuditResourceId => TenantId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;
}

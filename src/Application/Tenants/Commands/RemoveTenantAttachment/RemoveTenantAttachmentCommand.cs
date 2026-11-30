using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.RemoveTenantAttachment;

/// <summary>Removes the file of one side and deletes it from storage.</summary>
[Audited(AuditAction.RemoveTenantAttachment)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record RemoveTenantAttachmentCommand(
    Guid PropertyId,
    Guid TenantId,
    string Side,
    uint Version
) : IRequest<Result<TenantUpdatedDto>>, IConditionalPropertyCapabilities, ITransactionalRequest
{
    // Files are identity documents: removing one needs sensitive read as well.
    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        [Capabilities.TenantSensitiveRead];
}

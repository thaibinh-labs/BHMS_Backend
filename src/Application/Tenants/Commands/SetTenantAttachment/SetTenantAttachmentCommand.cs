using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.SetTenantAttachment;

/// <summary>
/// Adds or replaces the file of one side. <paramref name="Content"/> must be seekable and is read
/// here, never trusted for its type: <see cref="Common.Files.FileFormat"/> decides.
/// </summary>
[Audited(AuditAction.SetTenantAttachment)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record SetTenantAttachmentCommand(
    Guid PropertyId,
    Guid TenantId,
    string Side,
    uint Version,
    Stream Content,
    long Length
) : IRequest<Result<TenantUpdatedDto>>, IConditionalPropertyCapabilities, ITransactionalRequest
{
    // Files are identity documents: writing one needs sensitive read as well.
    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        [Capabilities.TenantSensitiveRead];
}

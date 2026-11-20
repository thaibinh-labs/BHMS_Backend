using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantAttachment;

/// <summary>Opens one file of an identity document. Needs tenant.sensitive.read as well as read.</summary>
[Authorize(Capabilities.TenantRead, AuthorizationScope.Property)]
public sealed record GetTenantAttachmentQuery(Guid PropertyId, Guid TenantId, string Side)
    : IRequest<Result<TenantAttachmentFileDto>>,
        IConditionalPropertyCapabilities
{
    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        [Capabilities.TenantSensitiveRead];
}

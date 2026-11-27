using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.EndTenantLink;

/// <summary>Ends the Tenant's active link at the Property. The reason is optional.</summary>
[Audited(AuditAction.EndTenantLink)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record EndTenantLinkCommand(
    Guid PropertyId,
    Guid TenantId,
    uint Version,
    string? Reason = null
) : IRequest<Result<TenantUpdatedDto>>, IPropertyRequest, ITransactionalRequest;

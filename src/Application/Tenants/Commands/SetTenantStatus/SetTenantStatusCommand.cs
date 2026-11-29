using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.SetTenantStatus;

/// <summary>
/// Sets a Tenant active or inactive with a reason. An inactive Tenant cannot be chosen for new work.
/// </summary>
[Audited(AuditAction.SetTenantStatus)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record SetTenantStatusCommand(
    Guid PropertyId,
    Guid TenantId,
    bool IsActive,
    string Reason,
    uint Version
) : IRequest<Result<TenantUpdatedDto>>, IPropertyRequest, ITransactionalRequest;

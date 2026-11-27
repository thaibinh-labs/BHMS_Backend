using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.ReactivateTenant;

/// <summary>Reactivates an inactive Tenant with a reason, so it can be chosen for new work again.</summary>
[Audited(AuditAction.ReactivateTenant)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record ReactivateTenantCommand(
    Guid PropertyId,
    Guid TenantId,
    string Reason,
    uint Version
) : IRequest<Result<TenantUpdatedDto>>, IPropertyRequest, ITransactionalRequest;

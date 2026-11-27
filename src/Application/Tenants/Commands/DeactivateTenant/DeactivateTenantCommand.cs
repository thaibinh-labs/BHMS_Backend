using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.DeactivateTenant;

/// <summary>
/// Deactivates a Tenant with a reason. A member of an active Contract or a Tenant with a current
/// stay is refused. Profile, links and history stay.
/// </summary>
[Audited(AuditAction.DeactivateTenant)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record DeactivateTenantCommand(
    Guid PropertyId,
    Guid TenantId,
    string Reason,
    uint Version
) : IRequest<Result<TenantUpdatedDto>>, IPropertyRequest, ITransactionalRequest;

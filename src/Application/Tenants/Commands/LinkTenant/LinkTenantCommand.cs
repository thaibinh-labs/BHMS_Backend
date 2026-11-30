using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.LinkTenant;

/// <summary>Owner only: starts a preparation link between an existing Tenant and the Property.</summary>
[Audited(AuditAction.LinkTenant)]
[Authorize(Capabilities.TenantManage, AuthorizationScope.Property)]
public sealed record LinkTenantCommand(Guid PropertyId, Guid TenantId, uint Version)
    : IRequest<Result<TenantUpdatedDto>>,
        IPropertyRequest,
        ITransactionalRequest;

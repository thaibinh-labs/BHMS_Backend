using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenant;

[Authorize(Capabilities.TenantRead, AuthorizationScope.Property)]
public sealed record GetTenantQuery(Guid PropertyId, Guid TenantId)
    : IRequest<Result<TenantDto>>,
        IPropertyRequest;

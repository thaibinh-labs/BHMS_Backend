using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantContractRoles;

/// <summary>
/// The Contract roles of a Tenant at the route Property, current and past. A separate read, so
/// the profile still loads when this one fails. It shows Contract data, so it
/// needs <c>contract.read</c> as well as <c>tenant.read</c>.
/// </summary>
[Authorize(Capabilities.TenantRead, AuthorizationScope.Property)]
public sealed record GetTenantContractRolesQuery(Guid PropertyId, Guid TenantId)
    : IRequest<Result<IReadOnlyList<TenantContractRoleDto>>>,
        IConditionalPropertyCapabilities
{
    public IReadOnlyCollection<string> RequiredPropertyCapabilities => [Capabilities.ContractRead];
}

using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantOccupancies;

/// <summary>
/// The stays of a Tenant at Rooms of the route Property: planned, active, ended and cancelled. A
/// separate read from the profile, and it shows Contract data, so it needs
/// <c>contract.read</c> as well as <c>tenant.read</c>.
/// </summary>
[Authorize(Capabilities.TenantRead, AuthorizationScope.Property)]
public sealed record GetTenantOccupanciesQuery(Guid PropertyId, Guid TenantId)
    : IRequest<Result<IReadOnlyList<TenantOccupancyDto>>>,
        IConditionalPropertyCapabilities
{
    public IReadOnlyCollection<string> RequiredPropertyCapabilities => [Capabilities.ContractRead];
}

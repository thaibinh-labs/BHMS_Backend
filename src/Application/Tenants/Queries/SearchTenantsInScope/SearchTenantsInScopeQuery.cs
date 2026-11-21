using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;

/// <summary>
/// Searches the whole management scope for the Owner, who links an existing Tenant to a Property.
/// Personal criteria: never logged, traced or put in a URL.
/// </summary>
[Authorize(Capabilities.TenantRead)]
public sealed record SearchTenantsInScopeQuery(
    string? FullName = null,
    string? Phone = null,
    string? DocumentNumber = null,
    Guid? NotLinkedToPropertyId = null
) : PagedQuery<TenantSummaryDto>;

using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenants;

/// <summary>Personal criteria: never logged, traced or put in a URL.</summary>
[Authorize(Capabilities.TenantRead, AuthorizationScope.Property)]
public sealed record SearchTenantsQuery(
    Guid PropertyId,
    string? FullName = null,
    string? Phone = null,
    string? DocumentNumber = null
) : PagedQuery<TenantSummaryDto>, IConditionalPropertyCapabilities
{
    public bool SearchesByDocumentNumber => !string.IsNullOrWhiteSpace(DocumentNumber);

    public IReadOnlyCollection<string> RequiredPropertyCapabilities =>
        SearchesByDocumentNumber ? [Capabilities.TenantSensitiveRead] : [];
}

using System.Linq.Expressions;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants;

/// <summary>
/// A Tenant belongs to a Property while it has an active link there. Ended links and links to
/// other Properties grant nothing. Route Property access is checked by authorization.
/// </summary>
internal static class TenantQueries
{
    internal static Expression<Func<Tenant, bool>> ActiveAt(Guid propertyId) =>
        tenant =>
            tenant.PropertyLinks.Any(link => link.PropertyId == propertyId && link.EndedAt == null);

    internal static Expression<Func<Tenant, bool>> NotActiveAt(Guid propertyId) =>
        tenant =>
            !tenant.PropertyLinks.Any(link =>
                link.PropertyId == propertyId && link.EndedAt == null
            );
}

using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants;

/// <summary>
/// A Tenant is readable at a Property only through an active preparation link there. Ended links
/// and links to other Properties grant nothing. Route Property access is checked by authorization.
/// </summary>
internal static class TenantReadAccess
{
    internal static IQueryable<Tenant> Readable(IApplicationDbContext context, Guid propertyId) =>
        context
            .Tenants.AsNoTracking()
            .Where(tenant =>
                context.TenantPropertyLinks.Any(link =>
                    link.TenantId == tenant.Id
                    && link.PropertyId == propertyId
                    && link.EndedAt == null
                )
            );
}

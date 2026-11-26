using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;

public sealed class SearchTenantsInScopeQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<SearchTenantsInScopeQuery, Result<PagedResult<TenantSummaryDto>>>
{
    public async Task<Result<PagedResult<TenantSummaryDto>>> Handle(
        SearchTenantsInScopeQuery request,
        CancellationToken cancellationToken
    )
    {
        // Only the Owner holds a global capability, so staff are refused before this point.
        var query = context.Tenants.AsNoTracking();
        if (request.NotLinkedToPropertyId is { } linkProperty)
        {
            // Linkable here: no active link yet. A Tenant whose link ended may be linked again.
            query = query.Where(tenant =>
                !tenant.PropertyLinks.Any(link =>
                    link.PropertyId == linkProperty && link.EndedAt == null
                )
            );
        }
        if (TextRules.Optional(request.FullName) is { } fullName)
        {
            var name = TenantText.NormalizeName(fullName);
            query = query.Where(tenant => tenant.NormalizedFullName.Contains(name));
        }
        if (TextRules.Optional(request.Phone) is { } phoneCriterion)
        {
            var phone = TenantText.NormalizePhone(phoneCriterion);
            query = query.Where(tenant =>
                tenant.NormalizedPhone != null && tenant.NormalizedPhone.Contains(phone)
            );
        }
        if (TextRules.Optional(request.DocumentNumber) is { } documentNumber)
        {
            var number = TenantText.NormalizeDocumentNumber(documentNumber);
            query = query.Where(tenant =>
                tenant.IdentityDocument != null
                && tenant.IdentityDocument.NormalizedNumber == number
            );
        }
        var page = await query
            .OrderBy(tenant => tenant.NormalizedFullName)
            .ThenBy(tenant => tenant.Id)
            .ToPagedResultAsync<Tenant, TenantSummaryDto>(
                request,
                mapper.ConfigurationProvider,
                cancellationToken
            );

        return page;
    }
}

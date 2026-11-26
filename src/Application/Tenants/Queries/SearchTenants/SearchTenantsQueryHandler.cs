using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenants;

public sealed class SearchTenantsQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<SearchTenantsQuery, Result<PagedResult<TenantSummaryDto>>>
{
    public Task<Result<PagedResult<TenantSummaryDto>>> Handle(
        SearchTenantsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Scope first, so filters, totalCount and paging only ever see readable Tenants.
        var query = context
            .Tenants.AsNoTracking()
            .Where(TenantQueries.ActiveAt(request.PropertyId));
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
        return query
            .OrderBy(tenant => tenant.NormalizedFullName)
            .ThenBy(tenant => tenant.Id)
            .ToPagedResultAsync<Tenant, TenantSummaryDto>(
                request,
                mapper.ConfigurationProvider,
                cancellationToken
            );
    }
}

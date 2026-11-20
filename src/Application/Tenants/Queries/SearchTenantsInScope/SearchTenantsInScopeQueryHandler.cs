using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;

public sealed class SearchTenantsInScopeQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService
) : IRequestHandler<SearchTenantsInScopeQuery, Result<PagedResult<TenantSummaryDto>>>
{
    public async Task<Result<PagedResult<TenantSummaryDto>>> Handle(
        SearchTenantsInScopeQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<PagedResult<TenantSummaryDto>>.Failure(
                ApplicationErrors.Unauthenticated()
            );
        }
        // Staff never see a Tenant outside their Properties, so only the Owner searches the scope.
        if (!await accessService.HasProtectedOwnerAssignmentAsync(userId, cancellationToken))
        {
            return Result<PagedResult<TenantSummaryDto>>.Failure(
                ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
            );
        }

        var query = context.Tenants.AsNoTracking();
        if (TenantText.Optional(request.FullName) is { } fullName)
        {
            var name = TenantText.NormalizeName(fullName);
            query = query.Where(tenant => tenant.NormalizedFullName.Contains(name));
        }
        if (TenantText.Optional(request.Phone) is { } phoneCriterion)
        {
            var phone = TenantText.NormalizePhone(phoneCriterion);
            query = query.Where(tenant =>
                tenant.NormalizedPhone != null && tenant.NormalizedPhone.Contains(phone)
            );
        }
        if (TenantText.Optional(request.DocumentNumber) is { } documentNumber)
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
            .ToPagedResultAsync(
                request,
                tenant => new TenantSummaryDto(
                    tenant.Id,
                    tenant.FullName,
                    tenant.Phone,
                    tenant.Status == TenantStatus.Active
                        ? StatusValues.Active
                        : StatusValues.Inactive,
                    tenant.Version
                ),
                cancellationToken
            );

        return page;
    }
}

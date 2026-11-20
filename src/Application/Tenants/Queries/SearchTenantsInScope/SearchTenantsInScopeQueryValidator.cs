using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Tenants.Messages;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;

public sealed class SearchTenantsInScopeQueryValidator
    : AbstractValidator<SearchTenantsInScopeQuery>
{
    public SearchTenantsInScopeQueryValidator()
    {
        Include(new PageRequestValidator<SearchTenantsInScopeQuery>());
        // At least one criterion, so the route can't list every Tenant in the scope.
        RuleFor(query => query.FullName)
            .Must(
                (query, _) =>
                    TenantText.Optional(query.FullName) is not null
                    || TenantText.Optional(query.Phone) is not null
                    || TenantText.Optional(query.DocumentNumber) is not null
            )
            .WithMessage(_ => TenantMessages.SearchCriterionRequired);
        RuleFor(query => query.FullName)
            .Must(value => TenantText.IsOptional(value, Tenant.FullNameMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Phone)
            .Must(value =>
                TenantText.Optional(value) is null
                || TenantText.IsValidPhone(value, Tenant.PhoneMaxLength)
            )
            .WithMessage(_ => TenantMessages.PhoneInvalid);
        RuleFor(query => query.DocumentNumber)
            .Must(value => TenantText.IsOptional(value, IdentityDocument.NumberMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}

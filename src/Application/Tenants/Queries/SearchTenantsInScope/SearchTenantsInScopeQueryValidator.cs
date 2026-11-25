using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Tenants.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;

public sealed class SearchTenantsInScopeQueryValidator
    : AbstractValidator<SearchTenantsInScopeQuery>
{
    public SearchTenantsInScopeQueryValidator()
    {
        Include(new PageRequestValidator<SearchTenantsInScopeQuery>());
        // At least one criterion, so the route can't list every Tenant in the scope. Listing the
        // Tenants not yet linked to one Property is the Owner's way to pick one, so it needs none.
        RuleFor(query => query.FullName)
            .Must(
                (query, _) =>
                    query.NotLinkedToPropertyId is not null
                    || TextRules.Optional(query.FullName) is not null
                    || TextRules.Optional(query.Phone) is not null
                    || TextRules.Optional(query.DocumentNumber) is not null
            )
            .WithMessage(_ => TenantMessages.SearchCriterionRequired);
        RuleFor(query => query.FullName)
            .Must(value => TextRules.IsOptional(value, Tenant.FullNameMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Phone)
            .Must(value =>
                TextRules.Optional(value) is null
                || TenantText.IsValidPhone(value, Tenant.PhoneMaxLength)
            )
            .WithMessage(_ => TenantMessages.PhoneInvalid);
        RuleFor(query => query.DocumentNumber)
            .Must(value => TextRules.IsOptional(value, IdentityDocument.NumberMaxLength))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}

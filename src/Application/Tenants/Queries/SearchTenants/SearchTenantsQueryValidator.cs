using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Tenants.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.SearchTenants;

public sealed class SearchTenantsQueryValidator : AbstractValidator<SearchTenantsQuery>
{
    public SearchTenantsQueryValidator()
    {
        Include(new PageRequestValidator<SearchTenantsQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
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

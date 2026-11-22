using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantContractRoles;

public sealed class GetTenantContractRolesQueryValidator
    : AbstractValidator<GetTenantContractRolesQuery>
{
    public GetTenantContractRolesQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}

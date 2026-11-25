using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantOccupancies;

public sealed class GetTenantOccupanciesQueryValidator
    : AbstractValidator<GetTenantOccupanciesQuery>
{
    public GetTenantOccupanciesQueryValidator()
    {
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
    }
}

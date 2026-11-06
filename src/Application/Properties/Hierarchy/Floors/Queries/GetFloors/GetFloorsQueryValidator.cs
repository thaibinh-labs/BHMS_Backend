using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

public sealed class GetFloorsQueryValidator : AbstractValidator<GetFloorsQuery>
{
    public GetFloorsQueryValidator()
    {
        Include(new PageRequestValidator<GetFloorsQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.BuildingId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Search)
            .Must(value =>
                value is null || value.Trim().Length <= PropertyQueryLimits.SearchMaxLength
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Status)
            .Must(value =>
                value is null || PropertyStatusExtensions.TryFromCanonicalValue(value, out _)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}

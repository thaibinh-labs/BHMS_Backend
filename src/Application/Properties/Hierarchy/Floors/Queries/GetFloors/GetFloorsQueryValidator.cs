using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

public sealed class GetFloorsQueryValidator : AbstractValidator<GetFloorsQuery>
{
    public GetFloorsQueryValidator()
    {
        Include(new PageRequestValidator<GetFloorsQuery>());
        RuleFor(query => query.PropertyId).NotEmpty();
        RuleFor(query => query.BuildingId).NotEmpty();
        RuleFor(query => query.Search)
            .Must(value =>
                value is null || value.Trim().Length <= PropertyQueryLimits.SearchMaxLength
            );
        RuleFor(query => query.Status)
            .Must(value =>
                value is null || PropertyStatusExtensions.TryFromCanonicalValue(value, out _)
            );
    }
}

using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;

public sealed class GetBuildingsQueryValidator : AbstractValidator<GetBuildingsQuery>
{
    public GetBuildingsQueryValidator()
    {
        Include(new PageRequestValidator<GetBuildingsQuery>());
        RuleFor(query => query.PropertyId).NotEmpty();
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

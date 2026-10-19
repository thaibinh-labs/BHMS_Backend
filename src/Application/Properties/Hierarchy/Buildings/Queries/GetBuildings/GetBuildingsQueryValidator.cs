using BHMS_Backend.Application.Common.Pagination;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;

public sealed class GetBuildingsQueryValidator : AbstractValidator<GetBuildingsQuery>
{
    public GetBuildingsQueryValidator()
    {
        Include(new PageRequestValidator<GetBuildingsQuery>());
        RuleFor(query => query.PropertyId).NotEmpty();
        RuleFor(query => query.Search).Must(value => value is null || value.Trim().Length <= 100);
        RuleFor(query => query.Status)
            .Must(value => value is null || value is "active" or "inactive");
    }
}

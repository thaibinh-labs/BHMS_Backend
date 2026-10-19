using BHMS_Backend.Application.Common.Pagination;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

public sealed class GetFloorsQueryValidator : AbstractValidator<GetFloorsQuery>
{
    public GetFloorsQueryValidator()
    {
        Include(new PageRequestValidator<GetFloorsQuery>());
        RuleFor(query => query.PropertyId).NotEmpty();
        RuleFor(query => query.BuildingId).NotEmpty();
        RuleFor(query => query.Search).Must(value => value is null || value.Trim().Length <= 100);
        RuleFor(query => query.Status)
            .Must(value => value is null || value is "active" or "inactive");
    }
}

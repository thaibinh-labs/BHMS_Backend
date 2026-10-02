namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;

public sealed class GetFloorsQueryValidator : AbstractValidator<GetFloorsQuery>
{
    public GetFloorsQueryValidator()
    {
        RuleFor(query => query.PropertyId).NotEmpty();
        RuleFor(query => query.BuildingId).NotEmpty();
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
        RuleFor(query => query.Page).Must((query, page) => page <= int.MaxValue / query.PageSize)
            .When(query => query.PageSize > 0);
        RuleFor(query => query.Search).Must(value => value is null || value.Trim().Length <= 100);
        RuleFor(query => query.Status).Must(value => value is null || value is "active" or "inactive");
    }
}

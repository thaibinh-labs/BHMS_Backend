using BHMS_Backend.Application.Common.Pagination;

namespace BHMS_Backend.Application.Properties.Queries.GetProperties;

public sealed class GetPropertiesQueryValidator : AbstractValidator<GetPropertiesQuery>
{
    public GetPropertiesQueryValidator()
    {
        Include(new PageRequestValidator<GetPropertiesQuery>());
        RuleFor(query => query.Search).Must(value => value is null || value.Trim().Length <= 100);
        RuleFor(query => query.Status)
            .Must(value => value is null || value is "active" or "inactive");
    }
}

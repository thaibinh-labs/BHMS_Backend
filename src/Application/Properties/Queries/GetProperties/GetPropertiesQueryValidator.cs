using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Queries.GetProperties;

public sealed class GetPropertiesQueryValidator : AbstractValidator<GetPropertiesQuery>
{
    public GetPropertiesQueryValidator()
    {
        Include(new PageRequestValidator<GetPropertiesQuery>());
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

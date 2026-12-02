using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Readings.Queries.SearchMeterReadings;

public sealed class SearchMeterReadingsQueryValidator : AbstractValidator<SearchMeterReadingsQuery>
{
    public SearchMeterReadingsQueryValidator()
    {
        Include(new PageRequestValidator<SearchMeterReadingsQuery>());
        RuleFor(query => query.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.MeterId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.BillingPeriodId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Context)
            .Must(value => value is null || ReadingContextValues.All.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Status)
            .Must(value => value is null || ReadingStatusValues.All.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}

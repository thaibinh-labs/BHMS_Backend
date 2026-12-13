using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Payments;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchRevenue;

public sealed class SearchRevenueQueryValidator : AbstractValidator<SearchRevenueQuery>
{
    public SearchRevenueQueryValidator()
    {
        Include(new PageRequestValidator<SearchRevenueQuery>());
        Include(new ReportSelectionValidator<SearchRevenueQuery>());
        RuleFor(query => query.Kind)
            .Must(value => value is null || RevenueKinds.All.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Method)
            .Must(value => value is null || PaymentValues.TryParseMethod(value, out _))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.Method)
            .Must((query, method) => method is null || query.Kind != RevenueKinds.Invoiced)
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}

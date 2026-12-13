using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchFinancialDebt;

public sealed class SearchFinancialDebtQueryValidator : AbstractValidator<SearchFinancialDebtQuery>
{
    public SearchFinancialDebtQueryValidator()
    {
        Include(new PageRequestValidator<SearchFinancialDebtQuery>());
        Include(new ReportSelectionValidator<SearchFinancialDebtQuery>());
        Include(new DebtCriteriaValidator<SearchFinancialDebtQuery>());
        RuleFor(query => query.RoomId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Bucket)
            .Must(value => value is null || DebtBucketNames.All.Contains(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}

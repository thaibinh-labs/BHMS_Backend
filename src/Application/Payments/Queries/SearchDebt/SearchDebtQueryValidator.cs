using BHMS_Backend.Application.Common.Pagination;

namespace BHMS_Backend.Application.Payments.Queries.SearchDebt;

public sealed class SearchDebtQueryValidator : AbstractValidator<SearchDebtQuery>
{
    public SearchDebtQueryValidator()
    {
        Include(new PageRequestValidator<SearchDebtQuery>());
        Include(new DebtFilterValidator<SearchDebtQuery>());
    }
}

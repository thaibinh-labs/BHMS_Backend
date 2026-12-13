using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;

public sealed class GetDebtBreakdownQueryValidator : AbstractValidator<GetDebtBreakdownQuery>
{
    public GetDebtBreakdownQueryValidator() =>
        Include(new ReportSelectionValidator<GetDebtBreakdownQuery>());
}

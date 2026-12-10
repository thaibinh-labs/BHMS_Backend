using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;

public sealed class GetFinancialSummaryQueryValidator : AbstractValidator<GetFinancialSummaryQuery>
{
    public GetFinancialSummaryQueryValidator() =>
        Include(new ReportSelectionValidator<GetFinancialSummaryQuery>());
}

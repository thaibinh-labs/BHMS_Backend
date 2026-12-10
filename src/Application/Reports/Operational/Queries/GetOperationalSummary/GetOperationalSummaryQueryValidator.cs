using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;

public sealed class GetOperationalSummaryQueryValidator
    : AbstractValidator<GetOperationalSummaryQuery>
{
    public GetOperationalSummaryQueryValidator() =>
        Include(new ReportSelectionValidator<GetOperationalSummaryQuery>());
}

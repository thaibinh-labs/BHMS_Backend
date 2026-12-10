using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;

public sealed class GetRevenueSeriesQueryValidator : AbstractValidator<GetRevenueSeriesQuery>
{
    public GetRevenueSeriesQueryValidator() =>
        Include(new ReportSelectionValidator<GetRevenueSeriesQuery>());
}

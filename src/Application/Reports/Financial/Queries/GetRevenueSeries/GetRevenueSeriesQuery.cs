using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;

/// <summary>Revenue and invoiced per calendar month, ending with the month of <c>To</c>.</summary>
[Authorize(Capabilities.ReportFinancialRead, AuthorizationScope.PropertyCollection)]
public sealed record GetRevenueSeriesQuery(
    IReadOnlyList<Guid>? PropertyIds = null,
    int Months = 6,
    DateOnly? To = null
) : IRequest<Result<RevenueSeriesDto>>, IReportSelection;

using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;

/// <summary>Revenue, invoiced, Debt, held Deposit and unallocated money of the selected Properties.</summary>
[Authorize(Capabilities.ReportFinancialRead, AuthorizationScope.PropertyCollection)]
public sealed record GetFinancialSummaryQuery(
    IReadOnlyList<Guid>? PropertyIds = null,
    DateOnly? From = null,
    DateOnly? To = null,
    bool Compare = false
) : IRequest<Result<FinancialSummaryDto>>, IReportSelection;

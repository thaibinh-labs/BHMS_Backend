using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;

/// <summary>Overdue Debt by days past due and the Rooms that owe the most.</summary>
[Authorize(Capabilities.ReportFinancialRead, AuthorizationScope.PropertyCollection)]
public sealed record GetDebtBreakdownQuery(IReadOnlyList<Guid>? PropertyIds = null)
    : IRequest<Result<DebtBreakdownDto>>,
        IReportSelection;

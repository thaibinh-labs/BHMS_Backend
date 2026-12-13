using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;

/// <summary>Room, Contract and Occupant figures of the selected Properties, and per Property.</summary>
[Authorize(Capabilities.ReportOperationalRead, AuthorizationScope.PropertyCollection)]
public sealed record GetOperationalSummaryQuery(IReadOnlyList<Guid>? PropertyIds = null)
    : IRequest<Result<OperationalSummaryDto>>,
        IReportSelection;

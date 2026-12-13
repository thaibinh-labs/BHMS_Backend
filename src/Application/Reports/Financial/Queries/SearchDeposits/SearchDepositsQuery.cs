using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchDeposits;

/// <summary>The held Deposits behind the Deposit figure, ended Contracts included, newest first.</summary>
[Authorize(Capabilities.ReportFinancialRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchDepositsQuery(
    Guid? ContractId = null,
    Guid? RoomId = null,
    DateTimeOffset? GeneratedAt = null
) : ReportPagedQuery<DepositRowDto>;

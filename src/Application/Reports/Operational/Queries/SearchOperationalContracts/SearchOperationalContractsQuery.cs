using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalContracts;

/// <summary>The active Contracts behind the Contract figures, soonest planned end first.</summary>
[Authorize(Capabilities.ReportOperationalRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchOperationalContractsQuery(
    Guid? RoomId = null,
    DateOnly? StartFrom = null,
    DateOnly? StartTo = null,
    bool? EndingSoon = null
) : ReportPagedQuery<OperationalContractRowDto>;

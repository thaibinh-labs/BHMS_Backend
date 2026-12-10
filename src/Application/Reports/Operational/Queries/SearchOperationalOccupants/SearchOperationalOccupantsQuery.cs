using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalOccupants;

/// <summary>The active stays behind the Occupant figure, by Property, Room and name.</summary>
[Authorize(Capabilities.ReportOperationalRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchOperationalOccupantsQuery(Guid? RoomId = null)
    : ReportPagedQuery<OperationalOccupantRowDto>;

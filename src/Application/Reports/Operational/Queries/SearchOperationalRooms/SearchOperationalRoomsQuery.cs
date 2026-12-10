using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalRooms;

/// <summary>The Rooms behind the Room figures, by Property, code and number.</summary>
[Authorize(Capabilities.ReportOperationalRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchOperationalRoomsQuery(
    Guid? BuildingId = null,
    Guid? FloorId = null,
    string? TypeLabel = null,
    string? Status = null
) : ReportPagedQuery<OperationalRoomRowDto>;

using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetPropertyRoomsQuery(
    Guid PropertyId,
    Guid? BuildingId = null,
    Guid? FloorId = null,
    string? TypeLabel = null,
    string? Status = null,
    string? Search = null,
    bool AvailableOnly = false,
    bool IndependentOnly = false
) : PagedQuery<RoomReadDto>, IPropertyRequest;

using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Rooms.Queries.GetRoom;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetRoomQuery(Guid PropertyId, Guid RoomId)
    : IRequest<Result<RoomReadDto>>,
        IPropertyRequest;

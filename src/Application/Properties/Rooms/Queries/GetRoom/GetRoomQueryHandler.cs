using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties.Rooms.Queries.GetRoom;

public sealed class GetRoomQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetRoomQuery, Result<RoomReadDto>>
{
    public async Task<Result<RoomReadDto>> Handle(
        GetRoomQuery request,
        CancellationToken cancellationToken
    )
    {
        var room = await RoomReadQuery
            .InProperty(context, request.PropertyId)
            .Where(row => row.Room.Id == request.RoomId)
            .ProjectTo<RoomReadDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);
        return room is null
            ? Result<RoomReadDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Room, request.RoomId)
            )
            : Result<RoomReadDto>.Success(room);
    }
}

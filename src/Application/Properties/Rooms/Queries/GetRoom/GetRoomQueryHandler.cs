using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Rooms.Queries.GetRoom;

public sealed class GetRoomQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver,
    IMapper mapper
) : IRequestHandler<GetRoomQuery, Result<RoomReadDto>>
{
    public async Task<Result<RoomReadDto>> Handle(
        GetRoomQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<RoomReadDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var room = await RoomReadQuery
            .Scoped(context, scope)
            .Where(row =>
                row.Room.Id == request.RoomId && row.Room.PropertyId == request.PropertyId
            )
            .ProjectTo<RoomReadDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);
        return room is null
            ? Result<RoomReadDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Room, request.RoomId)
            )
            : Result<RoomReadDto>.Success(room);
    }
}

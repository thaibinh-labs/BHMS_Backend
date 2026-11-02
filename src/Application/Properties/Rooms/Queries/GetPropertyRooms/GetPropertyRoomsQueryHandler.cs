using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;

public sealed class GetPropertyRoomsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver,
    IMapper mapper
) : IRequestHandler<GetPropertyRoomsQuery, Result<PagedResult<RoomReadDto>>>
{
    public async Task<Result<PagedResult<RoomReadDto>>> Handle(
        GetPropertyRoomsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<PagedResult<RoomReadDto>>.Failure(ApplicationErrors.Unauthenticated());
        }
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var query = RoomReadQuery.Scoped(context, scope);
        query = query.Where(row => row.Room.PropertyId == request.PropertyId);
        if (request.IndependentOnly)
        {
            query = query.Where(row => row.Room.BuildingId == null && row.Room.FloorId == null);
        }
        if (request.BuildingId is { } buildingId)
        {
            query = query.Where(row => row.Room.BuildingId == buildingId);
        }
        if (request.FloorId is { } floorId)
        {
            query = query.Where(row => row.Room.FloorId == floorId);
        }
        if (!string.IsNullOrWhiteSpace(request.TypeLabel))
        {
            var label = request.TypeLabel.Trim();
            query = query.Where(row => row.Room.TypeLabel == label);
        }
        if (!string.IsNullOrEmpty(request.Status))
        {
            var status = RoomStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(row => row.Room.Status == status);
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToUpperInvariant();
            query = query.Where(row => row.Room.NormalizedCode.Contains(search));
        }
        if (request.AvailableOnly)
        {
            query = query.Where(row => row.Room.Status == RoomStatus.Available);
        }
        return await query
            .OrderBy(row => row.Property.Code.NormalizedValue)
            .ThenBy(row => row.Room.NormalizedCode)
            .ThenBy(row => row.Room.Id)
            .ToPagedResultAsync<RoomReadRow, RoomReadDto>(
                request,
                mapper.ConfigurationProvider,
                cancellationToken
            );
    }
}

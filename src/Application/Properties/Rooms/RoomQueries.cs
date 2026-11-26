using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms;

/// <summary>Loads a Room tracked, found only under the route Property.</summary>
internal static class RoomQueries
{
    internal static async Task<Result<Room>> FindInPropertyAsync(
        this IQueryable<Room> rooms,
        Guid propertyId,
        Guid roomId,
        CancellationToken cancellationToken
    )
    {
        var room = await rooms.SingleOrDefaultAsync(
            candidate => candidate.Id == roomId && candidate.PropertyId == propertyId,
            cancellationToken
        );
        return room is null
            ? Result<Room>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Room,
                    roomId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Room>.Success(room);
    }
}

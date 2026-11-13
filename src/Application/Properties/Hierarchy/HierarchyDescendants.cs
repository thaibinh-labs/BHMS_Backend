using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy;

internal static class HierarchyDescendants
{
    /// <summary>
    /// Whether a Property, Building or Floor still has an active node below it, which blocks its
    /// deactivation. Pass the node's own ids; the levels below it are checked.
    /// </summary>
    internal static async Task<bool> AnyActiveAsync(
        this IApplicationDbContext context,
        Guid propertyId,
        Guid? buildingId,
        Guid? floorId,
        CancellationToken cancellationToken
    )
    {
        if (
            buildingId is null
            && await context.Buildings.AnyAsync(
                building =>
                    building.PropertyId == propertyId && building.Status == PropertyStatus.Active,
                cancellationToken
            )
        )
        {
            return true;
        }

        if (
            floorId is null
            && await context.Floors.AnyAsync(
                floor =>
                    floor.PropertyId == propertyId
                    && (buildingId == null || floor.BuildingId == buildingId)
                    && floor.Status == PropertyStatus.Active,
                cancellationToken
            )
        )
        {
            return true;
        }

        return await context.Rooms.AnyAsync(
            room =>
                room.PropertyId == propertyId
                && (buildingId == null || room.BuildingId == buildingId)
                && (floorId == null || room.FloorId == floorId)
                && room.Status != RoomStatus.Inactive,
            cancellationToken
        );
    }
}

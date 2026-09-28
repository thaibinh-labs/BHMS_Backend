using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Data;

/// <summary>
/// Checks persisted hierarchy rows before a Property lifecycle transition.
/// </summary>
internal sealed class PropertyDescendantChecker(ApplicationDbContext context) : IPropertyDescendantChecker
{
    public async Task<bool> HasActiveDescendantsAsync(
        Guid propertyId,
        CancellationToken cancellationToken = default)
    {
        var hasActiveBuilding = await context.Buildings.AnyAsync(
            building => building.PropertyId == propertyId
                && building.Status == Domain.Properties.PropertyStatus.Active,
            cancellationToken);

        if (hasActiveBuilding)
        {
            return true;
        }

        var hasActiveFloor = await context.Floors.AnyAsync(
            floor => floor.PropertyId == propertyId
                && floor.Status == Domain.Properties.PropertyStatus.Active,
            cancellationToken);

        if (hasActiveFloor)
        {
            return true;
        }

        return await context.Rooms.AnyAsync(
            room => room.PropertyId == propertyId
                && room.Status != Domain.Properties.RoomStatus.Inactive,
            cancellationToken);
    }
}

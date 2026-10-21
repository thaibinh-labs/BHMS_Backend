using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Queries;

internal sealed class RoomReadRow
{
    public required Room Room { get; init; }
    public required Property Property { get; init; }
    public Building? Building { get; init; }
    public Floor? Floor { get; init; }
}

internal static class RoomReadQuery
{
    internal static IQueryable<RoomReadRow> Scoped(
        IApplicationDbContext context,
        PropertyScope scope
    )
    {
        var rooms = context.Rooms.AsNoTracking();
        if (!scope.HasGlobalAccess)
        {
            var ids = scope.PropertyIds.ToArray();
            rooms = rooms.Where(room => ids.Contains(room.PropertyId));
        }
        return from room in rooms
            join property in context.Properties.AsNoTracking() on room.PropertyId equals property.Id
            join building in context.Buildings.AsNoTracking()
                on room.BuildingId equals building.Id
                into buildings
            from building in buildings.DefaultIfEmpty()
            join floor in context.Floors.AsNoTracking() on room.FloorId equals floor.Id into floors
            from floor in floors.DefaultIfEmpty()
            select new RoomReadRow
            {
                Room = room,
                Property = property,
                Building = building,
                Floor = floor,
            };
    }
}

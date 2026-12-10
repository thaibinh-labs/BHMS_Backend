using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Queries;

internal sealed class RoomReadRow
{
    public required Room Room { get; init; }
    public required Property Property { get; init; }
    public Building? Building { get; init; }
    public Floor? Floor { get; init; }

    /// <summary>Active Occupancies under Contracts of this Room.</summary>
    public int CurrentOccupantCount { get; init; }
}

internal static class RoomReadQuery
{
    internal static IQueryable<RoomReadRow> InProperty(
        IApplicationDbContext context,
        Guid propertyId
    ) => InScope(context, ReportScope.Of(propertyId));

    internal static IQueryable<RoomReadRow> InScope(
        IApplicationDbContext context,
        ReportScope scope
    )
    {
        var rooms = scope.Apply(context.Rooms.AsNoTracking(), room => room.PropertyId);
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
                // Counted here, with the same rule the capacity check uses: only active stays.
                CurrentOccupantCount = context.Occupancies.Count(occupancy =>
                    occupancy.Status == OccupancyStatus.Active
                    && context.Contracts.Any(contract =>
                        contract.Id == occupancy.ContractId && contract.RoomId == room.Id
                    )
                ),
            };
    }
}

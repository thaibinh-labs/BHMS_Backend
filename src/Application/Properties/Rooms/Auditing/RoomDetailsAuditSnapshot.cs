using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Auditing;

internal sealed record RoomDetailsAuditSnapshot(
    string TypeLabel,
    decimal? Area,
    long Amount,
    int Capacity,
    Guid? BuildingId,
    Guid? FloorId
)
{
    internal static RoomDetailsAuditSnapshot Capture(Room room) =>
        new(
            room.TypeLabel,
            room.Area,
            room.CurrentRentalPrice.Amount,
            room.Capacity,
            room.BuildingId,
            room.FloorId
        );

    internal IReadOnlyCollection<AuditFieldChange> ChangesTo(RoomDetailsAuditSnapshot after)
    {
        var changes = new List<AuditFieldChange>();
        if (TypeLabel != after.TypeLabel)
        {
            changes.Add(RoomAuditDefinitions.TypeLabel.Change(TypeLabel, after.TypeLabel));
        }
        if (Area != after.Area)
        {
            changes.Add(RoomAuditDefinitions.Area.Change(Area, after.Area));
        }
        if (Amount != after.Amount)
        {
            changes.Add(RoomAuditDefinitions.CurrentRentalAmount.Change(Amount, after.Amount));
        }
        if (Capacity != after.Capacity)
        {
            changes.Add(RoomAuditDefinitions.Capacity.Change(Capacity, after.Capacity));
        }
        if (BuildingId != after.BuildingId)
        {
            changes.Add(RoomAuditDefinitions.BuildingId.Change(BuildingId, after.BuildingId));
        }
        if (FloorId != after.FloorId)
        {
            changes.Add(RoomAuditDefinitions.FloorId.Change(FloorId, after.FloorId));
        }
        return changes;
    }
}

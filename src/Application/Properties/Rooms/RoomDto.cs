namespace BHMS_Backend.Application.Properties.Rooms;

public sealed record RoomDto(
    Guid Id,
    Guid PropertyId,
    Guid? BuildingId,
    Guid? FloorId,
    string Code,
    string TypeLabel,
    decimal? Area,
    long CurrentRentalAmount,
    int Capacity,
    string Status,
    uint Version
);

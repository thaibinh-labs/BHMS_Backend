namespace BHMS_Backend.Application.Properties.Rooms;

public sealed record RoomReadDto(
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
    uint Version,
    string PropertyCode,
    string PropertyName,
    string? BuildingCode,
    string? BuildingName,
    string? FloorCode,
    string? FloorName,
    int? CurrentOccupantCount
);

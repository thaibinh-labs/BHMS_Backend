using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateRoomRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string TypeLabel,
    [property: JsonRequired] long CurrentRentalAmount,
    [property: JsonRequired] int Capacity,
    [property: JsonRequired] string Status,
    Guid? BuildingId = null,
    Guid? FloorId = null,
    decimal? Area = null
);

public sealed record RoomResponse(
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

public sealed record UpdateRoomRequest(
    [property: JsonRequired] string TypeLabel,
    [property: JsonRequired] long CurrentRentalAmount,
    [property: JsonRequired] int Capacity,
    [property: JsonRequired] uint Version,
    decimal? Area = null,
    Guid? BuildingId = null,
    Guid? FloorId = null
);

public sealed record RoomStatusRequest(
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record RoomReadResponse(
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
    int CurrentOccupantCount
);

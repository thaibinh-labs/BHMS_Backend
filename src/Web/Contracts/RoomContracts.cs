using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateRoomRequest(
    [property: JsonRequired] Guid PropertyId,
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

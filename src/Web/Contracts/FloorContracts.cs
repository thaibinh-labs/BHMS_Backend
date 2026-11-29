using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateFloorRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Name,
    int? DisplayOrder
);

public sealed record UpdateFloorRequest(
    [property: JsonRequired] string Name,
    int? DisplayOrder,
    [property: JsonRequired] uint Version
);

public sealed record FloorStatusRequest(
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record FloorResponse(
    Guid Id,
    Guid PropertyId,
    Guid BuildingId,
    string Code,
    string Name,
    int? DisplayOrder,
    string Status,
    uint Version
);

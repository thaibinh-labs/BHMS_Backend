using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateBuildingRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Name
);

public sealed record UpdateBuildingRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] uint Version
);

public sealed record BuildingStatusRequest(
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record BuildingResponse(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Name,
    string Status,
    uint Version
);

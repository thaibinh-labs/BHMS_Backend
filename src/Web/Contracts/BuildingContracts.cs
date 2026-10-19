namespace BHMS_Backend.Web.Contracts;

public sealed record CreateBuildingRequest(string Code, string Name);

public sealed record UpdateBuildingRequest(string Name, uint Version);

public sealed record BuildingLifecycleRequest(string Reason, uint Version);

public sealed record BuildingResponse(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Name,
    string Status,
    uint Version
);

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateFloorRequest(string Code, string Name, int? DisplayOrder);

public sealed record UpdateFloorRequest(string Name, int? DisplayOrder, uint Version);

public sealed record FloorLifecycleRequest(string Reason, uint Version);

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

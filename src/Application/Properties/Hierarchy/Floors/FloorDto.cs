namespace BHMS_Backend.Application.Properties.Hierarchy.Floors;

public sealed record FloorDto(
    Guid Id,
    Guid PropertyId,
    Guid BuildingId,
    string Code,
    string Name,
    int? DisplayOrder,
    string Status,
    uint Version
);

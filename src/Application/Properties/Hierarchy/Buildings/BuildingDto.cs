namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings;

public sealed record BuildingDto(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Name,
    string Status,
    uint Version
);

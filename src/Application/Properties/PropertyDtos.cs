namespace BHMS_Backend.Application.Properties;

public sealed record PropertyDto(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version
);

public sealed record PropertyStatusDto(Guid Id, string Code, string Status, uint Version);

public sealed record PropertySummaryDto(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version
);

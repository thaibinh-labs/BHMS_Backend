using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreatePropertyRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Name,
    string? Address,
    string? Description
);

public sealed record UpdatePropertyRequest(
    [property: JsonRequired] string Name,
    string? Address,
    string? Description,
    [property: JsonRequired] uint Version
);

public sealed record PropertyStatusRequest(
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record PropertyResponse(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version
);

public sealed record PropertySummaryResponse(
    Guid Id,
    string Code,
    string Name,
    string? Address,
    string? Description,
    string Status,
    uint Version
);

public sealed record PropertyStatusResponse(Guid Id, string Code, string Status, uint Version);

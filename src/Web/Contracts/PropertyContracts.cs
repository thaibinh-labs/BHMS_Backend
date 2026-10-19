namespace BHMS_Backend.Web.Contracts;

public sealed record CreatePropertyRequest(
    string Code,
    string Name,
    string? Address,
    string? Description
);

public sealed record UpdatePropertyRequest(
    string Name,
    string? Address,
    string? Description,
    uint Version
);

public sealed record PropertyLifecycleRequest(string Reason, uint Version);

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

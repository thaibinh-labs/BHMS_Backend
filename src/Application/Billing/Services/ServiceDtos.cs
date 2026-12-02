namespace BHMS_Backend.Application.Billing.Services;

/// <summary>What a change returns; the client reloads the service list for the rest.</summary>
public sealed record ServiceChangedDto(Guid Id, Guid ServiceId, uint Version);

public sealed record PolicyVersionDto(
    Guid Id,
    string StartMonth,
    string Method,
    long? UnitPrice,
    long? FixedAmount,
    string? Note,
    string Status,
    uint Version
);

public sealed record PolicySeriesDto(
    Guid Id,
    string Name,
    string Timing,
    bool IsDefault,
    uint Version,
    IReadOnlyList<PolicyVersionDto> Versions
);

public sealed record ServiceDto(
    Guid Id,
    string Code,
    string Name,
    string Category,
    uint Version,
    IReadOnlyList<PolicySeriesDto> Series
);

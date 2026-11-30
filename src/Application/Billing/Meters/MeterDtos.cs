namespace BHMS_Backend.Application.Billing.Meters;

/// <summary>What a change returns; the client loads the detail for the rest.</summary>
public sealed record MeterChangedDto(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Status,
    uint Version
);

public sealed record MeterSummaryDto(
    Guid Id,
    string Code,
    string? Serial,
    string Utility,
    string Unit,
    string Status,
    Guid RoomId,
    string RoomCode,
    DateOnly? LatestReadingDate,
    long? LatestReadingValue,
    uint Version
);

public sealed record MeterReadingDto(
    Guid Id,
    string Context,
    DateOnly ReadingDate,
    long Value,
    string Status,
    DateTimeOffset RecordedAt
);

public sealed record MeterDto(
    Guid Id,
    Guid PropertyId,
    string Code,
    string? Serial,
    string? Note,
    string Utility,
    string Unit,
    string Status,
    Guid RoomId,
    string RoomCode,
    Guid? ReplacesMeterId,
    Guid? ReplacedByMeterId,
    IReadOnlyList<MeterReadingDto> Readings,
    uint Version
);

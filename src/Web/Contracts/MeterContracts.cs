using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateMeterRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Utility,
    [property: JsonRequired] string Kind,
    [property: JsonRequired] IReadOnlyList<Guid> RoomIds,
    [property: JsonRequired] DateOnly InitialReadingDate,
    [property: JsonRequired] long InitialReadingValue,
    string? Serial = null,
    string? Note = null
);

public sealed record UpdateMeterRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] uint Version,
    string? Serial = null,
    string? Note = null
);

public sealed record MeterStatusRequest(
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record ReplaceMeterRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] DateOnly ReplacementDate,
    [property: JsonRequired] long FinalReadingValue,
    [property: JsonRequired] long InitialReadingValue,
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version,
    string? Serial = null,
    string? Note = null
);

public sealed record SearchMetersRequest(
    string? Code = null,
    string? Serial = null,
    Guid? RoomId = null,
    string? Utility = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record MeterChangedResponse(
    Guid Id,
    Guid PropertyId,
    string Code,
    string Status,
    uint Version
);

public sealed record MeterRoomResponse(Guid RoomId, string RoomCode);

public sealed record MeterSummaryResponse(
    Guid Id,
    string Code,
    string? Serial,
    string Utility,
    string Unit,
    string Kind,
    string Status,
    IReadOnlyList<MeterRoomResponse> Rooms,
    DateOnly? LatestReadingDate,
    long? LatestReadingValue,
    uint Version
);

public sealed record MeterReadingResponse(
    Guid Id,
    string Context,
    DateOnly ReadingDate,
    long Value,
    string Status,
    DateTimeOffset RecordedAt
);

public sealed record MeterResponse(
    Guid Id,
    Guid PropertyId,
    string Code,
    string? Serial,
    string? Note,
    string Utility,
    string Unit,
    string Kind,
    string Status,
    IReadOnlyList<MeterRoomResponse> Rooms,
    Guid? ReplacesMeterId,
    Guid? ReplacedByMeterId,
    IReadOnlyList<MeterReadingResponse> Readings,
    uint Version
);

using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record OpenBillingPeriodRequest(DateOnly? StartDate = null);

public sealed record BillingPeriodResponse(
    Guid Id,
    Guid PropertyId,
    string Code,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    DateOnly ReadingWindowStart,
    DateOnly ReadingWindowEnd,
    uint Version
);

public sealed record ReadingSheetRowResponse(
    Guid MeterId,
    string MeterCode,
    string Utility,
    string Unit,
    string Kind,
    IReadOnlyList<MeterRoomResponse> Rooms,
    bool Required,
    DateOnly? PreviousReadingDate,
    long? PreviousValue,
    Guid? ReadingId,
    DateOnly? ReadingDate,
    long? Value,
    long? Consumption
);

public sealed record ReadingSheetResponse(
    BillingPeriodResponse Period,
    int MissingCount,
    IReadOnlyList<ReadingSheetRowResponse> Rows
);

public sealed record PeriodicReadingRequestRow(
    [property: JsonRequired] Guid MeterId,
    [property: JsonRequired] DateOnly ReadingDate,
    [property: JsonRequired] long Value
);

public sealed record RecordPeriodicReadingsRequest(
    [property: JsonRequired] IReadOnlyList<PeriodicReadingRequestRow> Readings
);

public sealed record RecordedReadingResponse(Guid MeterId, Guid ReadingId);

public sealed record RejectedReadingResponse(Guid MeterId, string Reason, string Message);

public sealed record PeriodicReadingsResultResponse(
    IReadOnlyList<RecordedReadingResponse> Recorded,
    IReadOnlyList<RejectedReadingResponse> Rejected
);

public sealed record CorrectMeterReadingRequest(
    [property: JsonRequired] DateOnly ReadingDate,
    [property: JsonRequired] long Value,
    [property: JsonRequired] string Reason
);

public sealed record SearchMeterReadingsRequest(
    Guid? MeterId = null,
    Guid? BillingPeriodId = null,
    string? Context = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20
);

public sealed record MeterReadingRowResponse(
    Guid Id,
    Guid MeterId,
    string MeterCode,
    string Context,
    DateOnly ReadingDate,
    long Value,
    string Status,
    Guid? BillingPeriodId,
    string? Reason,
    Guid? SupersededById,
    DateTimeOffset RecordedAt
);

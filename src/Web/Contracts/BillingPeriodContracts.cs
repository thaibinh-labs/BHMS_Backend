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
    Guid RoomId,
    string RoomCode,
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

public sealed record RecordServiceUsageRequest(
    [property: JsonRequired] Guid ContractId,
    [property: JsonRequired] Guid ServiceId,
    [property: JsonRequired] long Quantity
);

public sealed record CorrectServiceUsageRequest(
    [property: JsonRequired] long Quantity,
    [property: JsonRequired] string Reason
);

public sealed record ServiceUsageResponse(
    Guid Id,
    Guid ContractId,
    Guid ServiceId,
    long Quantity,
    string Status,
    string? Reason
);

public sealed record ChargeSegmentResponse(
    Guid MeterId,
    Guid FromReadingId,
    Guid ToReadingId,
    long FromValue,
    long ToValue,
    long Units
);

public sealed record ChargeLineResponse(
    Guid ServiceId,
    string ServiceCode,
    Guid SeriesId,
    Guid VersionId,
    string Method,
    long Quantity,
    long? UnitPrice,
    long? FixedAmount,
    long Amount,
    int ChargeableDays,
    int DaysInMonth,
    int OccupantDays,
    string Explanation,
    IReadOnlyList<ChargeSegmentResponse> Segments
);

public sealed record ChargeBlockerResponse(Guid ServiceId, string ServiceCode, string Code);

public sealed record ContractChargesResponse(
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    DateOnly? ActualEndDate,
    bool Finalized,
    long Total,
    IReadOnlyList<ChargeLineResponse> Charges,
    IReadOnlyList<ChargeBlockerResponse> Blockers,
    IReadOnlyList<ContractUsageResponse> Usages
);

public sealed record ContractUsageResponse(Guid Id, Guid ServiceId, long Quantity);

public sealed record PeriodChargesResponse(
    Guid BillingPeriodId,
    string Code,
    string Status,
    int BlockerCount,
    long Total,
    IReadOnlyList<ContractChargesResponse> Contracts
);

public sealed record FinalizedChargeResponse(
    Guid Id,
    Guid BillingPeriodId,
    string Month,
    Guid ContractId,
    ChargeLineResponse Charge,
    DateTimeOffset FinalizedAt
);

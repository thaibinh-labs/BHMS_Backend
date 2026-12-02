namespace BHMS_Backend.Application.Billing.Charges;

public sealed record ServiceUsageDto(
    Guid Id,
    Guid ContractId,
    Guid ServiceId,
    long Quantity,
    string Status,
    string? Reason
);

public sealed record ChargeSegmentDto(
    Guid MeterId,
    Guid FromReadingId,
    Guid ToReadingId,
    long FromValue,
    long ToValue,
    long Units
);

public sealed record ChargeLineDto(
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
    IReadOnlyList<ChargeSegmentDto> Segments
);

public sealed record ChargeBlockerDto(Guid ServiceId, string ServiceCode, string Code);

/// <summary>The official usage of a service, so a quantity can be corrected.</summary>
public sealed record ContractUsageDto(Guid Id, Guid ServiceId, long Quantity);

public sealed record ContractChargesDto(
    Guid ContractId,
    string ContractCode,
    Guid RoomId,
    string RoomCode,
    DateOnly? ActualEndDate,
    bool Finalized,
    long Total,
    IReadOnlyList<ChargeLineDto> Charges,
    IReadOnlyList<ChargeBlockerDto> Blockers,
    IReadOnlyList<ContractUsageDto> Usages
);

public sealed record PeriodChargesDto(
    Guid BillingPeriodId,
    string Code,
    string Status,
    int BlockerCount,
    long Total,
    IReadOnlyList<ContractChargesDto> Contracts
);

namespace BHMS_Backend.Application.Billing.Readings;

public sealed record MeterReadingRowDto(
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

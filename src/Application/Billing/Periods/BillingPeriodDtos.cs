namespace BHMS_Backend.Application.Billing.Periods;

public sealed record BillingPeriodDto(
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

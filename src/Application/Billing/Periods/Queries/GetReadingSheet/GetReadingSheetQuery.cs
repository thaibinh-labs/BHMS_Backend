using BHMS_Backend.Application.Billing.Meters;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Periods.Queries.GetReadingSheet;

/// <summary>
/// One row per active Meter of the Property. <c>Required</c> marks the Meters covering a Room with
/// a Contract during the period; a required row without a reading is missing.
/// </summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record GetReadingSheetQuery(Guid PropertyId, Guid BillingPeriodId)
    : IRequest<Result<ReadingSheetDto>>,
        IPropertyRequest;

public sealed record ReadingSheetRowDto(
    Guid MeterId,
    string MeterCode,
    string Utility,
    string Unit,
    string Kind,
    IReadOnlyList<MeterRoomDto> Rooms,
    bool Required,
    DateOnly? PreviousReadingDate,
    long? PreviousValue,
    Guid? ReadingId,
    DateOnly? ReadingDate,
    long? Value,
    long? Consumption
);

public sealed record ReadingSheetDto(
    BillingPeriodDto Period,
    int MissingCount,
    IReadOnlyList<ReadingSheetRowDto> Rows
);

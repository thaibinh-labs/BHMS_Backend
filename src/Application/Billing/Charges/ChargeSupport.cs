using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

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

public static class ChargeConstraintNames
{
    public const string OneUsagePerService = "UX_ServiceUsages_Period_Contract_Service_Official";
}

public static class ChargeFields
{
    public const string ServiceId = "ServiceId";
}

internal static class ChargeErrors
{
    internal static ApplicationError UsageExists() =>
        ApplicationErrors.Duplicate(
            BillingMessages.UsageAlreadyRecorded,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError UsageServiceInvalid() =>
        ApplicationErrors.Validation(ChargeFields.ServiceId, BillingMessages.UsageServiceInvalid);

    internal static ApplicationError UsageNotCorrectable() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.UsageNotCorrectable,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );
}

internal static class ChargeMapping
{
    private static readonly System.Text.Json.JsonSerializerOptions s_json = new(
        System.Text.Json.JsonSerializerDefaults.Web
    );

    /// <summary>A stored charge, read back with the breakdown it was finalized with.</summary>
    internal static ChargeLineDto ToDto(this FinalizedCharge charge, string serviceCode) =>
        new ChargeLine(
            charge.ContractId,
            charge.ServiceId,
            charge.SeriesId,
            charge.PolicyVersionId,
            charge.Method,
            charge.Quantity,
            charge.UnitPrice,
            charge.FixedAmount,
            charge.Amount,
            System.Text.Json.JsonSerializer.Deserialize<ChargeBreakdown>(charge.Breakdown, s_json)!
        ).ToDto(serviceCode);

    internal static ChargeLineDto ToDto(this ChargeLine line, string serviceCode) =>
        new(
            line.ServiceId,
            serviceCode,
            line.SeriesId,
            line.VersionId,
            line.Method.ToCanonicalValue(),
            line.Quantity,
            line.UnitPrice,
            line.FixedAmount,
            line.Amount,
            line.Breakdown.ChargeableDays,
            line.Breakdown.DaysInMonth,
            line.Breakdown.OccupantDays,
            line.Breakdown.Explanation,
            line.Breakdown.Segments.Select(segment => new ChargeSegmentDto(
                    segment.MeterId,
                    segment.FromReadingId,
                    segment.ToReadingId,
                    segment.FromValue,
                    segment.ToValue,
                    segment.Units
                ))
                .ToList()
        );
}

using System.Text.Json;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges;

internal static class ChargeMapping
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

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
            JsonSerializer.Deserialize<ChargeBreakdown>(charge.Breakdown, s_json)!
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

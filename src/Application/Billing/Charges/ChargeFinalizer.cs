using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges;

/// <summary>
/// Stores the charges of Contracts as final. Both finalizations use it, so a Contract finalized
/// on its own is never charged twice.
/// </summary>
internal static class ChargeFinalizer
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    /// <summary>The ids of the Contracts already final for the period.</summary>
    internal static async Task<HashSet<Guid>> FinalizedContractsAsync(
        IApplicationDbContext context,
        Guid periodId,
        CancellationToken cancellationToken
    ) =>
        [
            .. await context
                .ContractChargeFinalizations.Where(mark => mark.BillingPeriodId == periodId)
                .Select(mark => mark.ContractId)
                .ToListAsync(cancellationToken),
        ];

    /// <summary>Adds the charges and the final mark of each subject; returns the charge count.</summary>
    internal static int Store(
        IApplicationDbContext context,
        ChargeInputs inputs,
        IEnumerable<(ChargeSubject Subject, ChargeResult Result)> computed
    )
    {
        var count = 0;
        foreach (var (subject, result) in computed)
        {
            foreach (var line in result.Lines)
            {
                context.FinalizedCharges.Add(
                    FinalizedCharge.From(
                        inputs.Period,
                        line,
                        JsonSerializer.Serialize(line.Breakdown, s_json)
                    )
                );
                count++;
            }
            context.ContractChargeFinalizations.Add(
                ContractChargeFinalization.For(inputs.Period, subject.Contract.ContractId)
            );
        }
        return count;
    }
}

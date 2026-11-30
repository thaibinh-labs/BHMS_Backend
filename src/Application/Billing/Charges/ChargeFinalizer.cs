using System.Globalization;
using System.Text.Json;
using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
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

    /// <summary>An earlier period of the Property that is still open, if any.</summary>
    internal static Task<string?> EarlierOpenPeriodAsync(
        IApplicationDbContext context,
        BillingPeriod period,
        CancellationToken cancellationToken
    ) =>
        context
            .BillingPeriods.Where(candidate =>
                candidate.PropertyId == period.PropertyId
                && candidate.StartDate < period.StartDate
                && candidate.Status == BillingPeriodStatus.Open
            )
            .OrderBy(candidate => candidate.StartDate)
            .Select(candidate => candidate.Code)
            .FirstOrDefaultAsync(cancellationToken);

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

    internal static ApplicationError Blocked(int count) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.PeriodHasBlockers, count),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError PreviousOpen(string code) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.PreviousPeriodOpen, code),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError NotEnded(BillingPeriod period) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(
                BillingMessages.PeriodNotEnded,
                period.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            ),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError Lifecycle(string message) =>
        ApplicationErrors.Lifecycle(message, AuditReasonCode.BillingPeriodLifecycleConflict);

    /// <summary>
    /// Refuses a price change starting in or before a month that already has a finalized
    /// charge (DEC-088).
    /// </summary>
    internal static ApplicationError MonthLocked(DateOnly month) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(
                BillingMessages.PriceMonthLocked,
                ServicePolicyVersion.MonthCode(month)
            ),
            AuditReasonCode.ServiceLifecycleConflict
        );
}

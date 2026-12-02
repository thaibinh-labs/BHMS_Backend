using BHMS_Backend.Application.Billing.Charges;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Periods;

internal static class BillingPeriodQueries
{
    internal static BillingPeriodDto ToDto(this BillingPeriod period) =>
        new(
            period.Id,
            period.PropertyId,
            period.Code,
            period.StartDate,
            period.EndDate,
            period.Status.ToCanonicalValue(),
            period.ReadingWindowStart,
            period.ReadingWindowEnd,
            period.Version
        );

    internal static async Task<Result<BillingPeriod>> FindInPropertyAsync(
        this IQueryable<BillingPeriod> periods,
        Guid propertyId,
        Guid periodId,
        CancellationToken cancellationToken
    )
    {
        var period = await periods.SingleOrDefaultAsync(
            candidate => candidate.Id == periodId && candidate.PropertyId == propertyId,
            cancellationToken
        );
        return period is null
            ? Result<BillingPeriod>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.BillingPeriod,
                    periodId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<BillingPeriod>.Success(period);
    }

    /// <summary>
    /// Active Meters that need a periodic reading in the period: those of a Room where a
    /// Contract still there at the end uses <c>metered_room</c> for that utility (DEC-092).
    /// </summary>
    internal static async Task<HashSet<Guid>> RequiredMeterIdsAsync(
        this IApplicationDbContext context,
        BillingPeriod period,
        CancellationToken cancellationToken
    ) => (await ChargeInputs.LoadAsync(context, period, cancellationToken)).RequiredMeterIds();

    /// <summary>The code of the earliest period of the Property that is still open before this one.</summary>
    internal static Task<string?> EarlierOpenCodeAsync(
        this IQueryable<BillingPeriod> periods,
        BillingPeriod period,
        CancellationToken cancellationToken
    ) =>
        periods
            .Where(candidate =>
                candidate.PropertyId == period.PropertyId
                && candidate.StartDate < period.StartDate
                && candidate.Status == BillingPeriodStatus.Open
            )
            .OrderBy(candidate => candidate.StartDate)
            .Select(candidate => candidate.Code)
            .FirstOrDefaultAsync(cancellationToken);
}

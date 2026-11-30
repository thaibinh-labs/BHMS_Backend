using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;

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

public static class BillingPeriodConstraintNames
{
    public const string CodeUnique = "UX_BillingPeriods_PropertyId_Code";
}

public static class BillingPeriodFields
{
    public const string StartDate = "StartDate";
}

internal static class BillingPeriodErrors
{
    internal static ApplicationError StartRequired() =>
        ApplicationErrors.Validation(
            BillingPeriodFields.StartDate,
            BillingMessages.PeriodStartRequired
        );

    internal static ApplicationError StartNotAllowed() =>
        ApplicationErrors.Validation(
            BillingPeriodFields.StartDate,
            BillingMessages.PeriodStartNotAllowed
        );

    internal static ApplicationError NotStarted(DateOnly start) =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(BillingMessages.PeriodNotStarted, start.ToString("yyyy-MM-dd")),
            AuditReasonCode.BillingPeriodLifecycleConflict
        );

    internal static ApplicationError Duplicate() =>
        ApplicationErrors.Duplicate(
            BillingMessages.DuplicatePeriod,
            AuditReasonCode.BillingPeriodDuplicate
        );

    internal static ApplicationError Finalized() =>
        ApplicationErrors.Lifecycle(
            BillingMessages.PeriodFinalized,
            AuditReasonCode.BillingPeriodLifecycleConflict
        );
}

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
    /// Active Meters that need a periodic reading in the period: every active Meter covering a
    /// Room with a Contract during it. The policy-based set replaces this once charges are
    /// finalized (DEC-090).
    /// </summary>
    internal static async Task<HashSet<Guid>> RequiredMeterIdsAsync(
        this IApplicationDbContext context,
        BillingPeriod period,
        CancellationToken cancellationToken
    )
    {
        var rooms = context
            .Contracts.AsNoTracking()
            .Where(contract =>
                contract.PropertyId == period.PropertyId
                && (
                    contract.Status == ContractStatus.Active
                    || contract.Status == ContractStatus.Ended
                )
                && contract.StartDate <= period.EndDate
                && (contract.ActualEndDate == null || contract.ActualEndDate > period.StartDate)
            )
            .Select(contract => contract.RoomId);
        var meters = await context
            .MeterRooms.AsNoTracking()
            .Where(room => room.IsActive && rooms.Contains(room.RoomId))
            .Select(room => room.MeterId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. meters];
    }
}

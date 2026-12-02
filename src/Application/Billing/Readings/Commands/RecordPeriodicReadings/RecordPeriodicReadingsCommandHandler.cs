using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Periods.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Billing.Readings.Commands.RecordPeriodicReadings;

public sealed class RecordPeriodicReadingsCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<RecordPeriodicReadingsCommand, Result<PeriodicReadingsResultDto>>
{
    public async Task<Result<PeriodicReadingsResultDto>> Handle(
        RecordPeriodicReadingsCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.BillingPeriods.FindInPropertyAsync(
            request.PropertyId,
            request.BillingPeriodId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<PeriodicReadingsResultDto>.Failure(loaded.Error);
        }
        var period = loaded.Value;
        if (period.Status != BillingPeriodStatus.Open)
        {
            return Result<PeriodicReadingsResultDto>.Failure(BillingPeriodErrors.Finalized());
        }

        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var meterIds = request.Readings.Select(row => row.MeterId).Distinct().ToArray();
        var meters = await context
            .Meters.AsNoTracking()
            .Where(meter => meter.PropertyId == request.PropertyId && meterIds.Contains(meter.Id))
            .ToDictionaryAsync(meter => meter.Id, cancellationToken);
        var official = (
            await context
                .MeterReadings.AsNoTracking()
                .Where(reading =>
                    meterIds.Contains(reading.MeterId) && reading.Status == ReadingStatus.Official
                )
                .ToListAsync(cancellationToken)
        ).ToLookup(reading => reading.MeterId);
        var seen = new HashSet<Guid>();
        var recorded = new List<RecordedReadingDto>();
        var rejected = new List<RejectedReadingDto>();

        foreach (var row in request.Readings)
        {
            var own = official[row.MeterId].ToList();
            var (previous, next) = ReadingChecks.Neighbours(own, row.ReadingDate);
            var rejection = Check(row, period, today, meters, own, previous, next, seen);
            if (rejection is { } reason)
            {
                rejected.Add(new(row.MeterId, reason.Code, reason.Message));
                continue;
            }
            var reading = MeterReading.RecordPeriodic(
                row.MeterId,
                period,
                row.ReadingDate,
                row.Value,
                previous,
                next,
                today
            );
            context.MeterReadings.Add(reading);
            recorded.Add(new(row.MeterId, reading.Id));
        }

        if (recorded.Count == 0)
        {
            // Nothing saved: no audit event.
            audit.Skip();
        }
        else
        {
            audit.Change([
                BillingPeriodAuditDefinitions.RecordedCount.Change(null, recorded.Count),
            ]);
            await context.SaveChangesAsync(cancellationToken);
        }
        return Result<PeriodicReadingsResultDto>.Success(new(recorded, rejected));
    }

    /// <summary>The first reason the row cannot be saved, as a stable code and a message; null when it can.</summary>
    private static (string Code, string Message)? Check(
        PeriodicReadingInput row,
        BillingPeriod period,
        DateOnly today,
        IReadOnlyDictionary<Guid, Meter> meters,
        IReadOnlyList<MeterReading> official,
        MeterReading? previous,
        MeterReading? next,
        HashSet<Guid> seen
    )
    {
        if (!seen.Add(row.MeterId))
        {
            return (ReadingRejection.RepeatedInRequest, BillingMessages.MeterRepeatedInRequest);
        }
        if (!meters.TryGetValue(row.MeterId, out var meter))
        {
            return (ReadingRejection.MeterNotFound, BillingMessages.MeterNotFoundInRequest);
        }
        if (meter.Status != MeterStatus.Active)
        {
            return (ReadingRejection.MeterNotActive, BillingMessages.MeterNotActive);
        }
        if (!ChargeCalculator.ServesPeriod(period, row.MeterId, official))
        {
            return (ReadingRejection.MeterNotInPeriod, BillingMessages.MeterNotInPeriod);
        }
        if (
            official.Any(reading =>
                reading.Context == ReadingContext.Periodic && reading.BillingPeriodId == period.Id
            )
        )
        {
            return (ReadingRejection.AlreadyRecorded, BillingMessages.ReadingAlreadyRecorded);
        }
        if (!period.AcceptsPeriodicDate(row.ReadingDate) || row.ReadingDate > today)
        {
            return (ReadingRejection.DateInvalid, ReadingChecks.OutsideWindow(period));
        }
        if (ReadingChecks.Problem(row.ReadingDate, row.Value, previous, next) is { } problem)
        {
            return (
                problem.Field == ReadingFields.ReadingDate
                    ? ReadingRejection.DateInvalid
                    : ReadingRejection.ValueInvalid,
                problem.Message
            );
        }
        return null;
    }
}

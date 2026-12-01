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
        var recordedBefore = await context
            .MeterReadings.AsNoTracking()
            .Where(reading =>
                reading.BillingPeriodId == period.Id
                && reading.Context == ReadingContext.Periodic
                && reading.Status == ReadingStatus.Official
                && meterIds.Contains(reading.MeterId)
            )
            .Select(reading => reading.MeterId)
            .ToListAsync(cancellationToken);
        var taken = new HashSet<Guid>(recordedBefore);
        var openings = await context
            .MeterReadings.AsNoTracking()
            .Where(reading =>
                meterIds.Contains(reading.MeterId)
                && (
                    reading.Context == ReadingContext.Initial
                    || reading.Context == ReadingContext.ReplacementIn
                )
            )
            .ToListAsync(cancellationToken);
        var seen = new HashSet<Guid>();
        var recorded = new List<RecordedReadingDto>();
        var rejected = new List<RejectedReadingDto>();

        foreach (var row in request.Readings)
        {
            if (!seen.Add(row.MeterId))
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        ReadingRejection.RepeatedInRequest,
                        BillingMessages.MeterRepeatedInRequest
                    )
                );
                continue;
            }
            if (!meters.TryGetValue(row.MeterId, out var meter))
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        ReadingRejection.MeterNotFound,
                        BillingMessages.MeterNotFoundInRequest
                    )
                );
                continue;
            }
            if (meter.Status != MeterStatus.Active)
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        ReadingRejection.MeterNotActive,
                        BillingMessages.MeterNotActive
                    )
                );
                continue;
            }
            if (!ChargeCalculator.ServesPeriod(period, row.MeterId, openings))
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        ReadingRejection.MeterNotInPeriod,
                        BillingMessages.MeterNotInPeriod
                    )
                );
                continue;
            }
            if (taken.Contains(row.MeterId))
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        ReadingRejection.AlreadyRecorded,
                        BillingMessages.ReadingAlreadyRecorded
                    )
                );
                continue;
            }
            if (!period.AcceptsPeriodicDate(row.ReadingDate) || row.ReadingDate > today)
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        ReadingRejection.DateInvalid,
                        ReadingChecks.OutsideWindow(period)
                    )
                );
                continue;
            }
            var (previous, next) = await context.MeterReadings.NeighboursAsync(
                row.MeterId,
                row.ReadingDate,
                null,
                cancellationToken
            );
            if (ReadingChecks.Problem(row.ReadingDate, row.Value, previous, next) is { } problem)
            {
                rejected.Add(
                    new(
                        row.MeterId,
                        problem.Field == ReadingFields.ReadingDate
                            ? ReadingRejection.DateInvalid
                            : ReadingRejection.ValueInvalid,
                        problem.Message
                    )
                );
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
}

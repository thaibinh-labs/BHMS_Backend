using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Billing.Readings.Commands.CorrectMeterReading;

public sealed class CorrectMeterReadingCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<CorrectMeterReadingCommand, Result<MeterReadingRowDto>>
{
    public async Task<Result<MeterReadingRowDto>> Handle(
        CorrectMeterReadingCommand request,
        CancellationToken cancellationToken
    )
    {
        var found = await (
            from reading in context.MeterReadings
            join meter in context.Meters on reading.MeterId equals meter.Id
            where reading.Id == request.MeterReadingId && meter.PropertyId == request.PropertyId
            select new { Reading = reading, MeterCode = meter.Code }
        ).SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return Result<MeterReadingRowDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.MeterReading,
                    request.MeterReadingId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        var original = found.Reading;
        audit.Resource(original.MeterId);
        var period = original.BillingPeriodId is { } periodId
            ? await context.BillingPeriods.SingleOrDefaultAsync(
                candidate => candidate.Id == periodId,
                cancellationToken
            )
            : null;
        if (
            original.Context != ReadingContext.Periodic
            || original.Status != ReadingStatus.Official
            || period is not { Status: BillingPeriodStatus.Open }
        )
        {
            return Result<MeterReadingRowDto>.Failure(ReadingErrors.NotCorrectable());
        }

        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        if (!period.AcceptsPeriodicDate(request.ReadingDate) || request.ReadingDate > today)
        {
            return Result<MeterReadingRowDto>.Failure(
                ApplicationErrors.Validation(
                    ReadingFields.ReadingDate,
                    ReadingChecks.OutsideWindow(period)
                )
            );
        }
        var (previous, next) = await context.MeterReadings.NeighboursAsync(
            original.MeterId,
            request.ReadingDate,
            original.Id,
            cancellationToken
        );
        if (
            ReadingChecks.Problem(request.ReadingDate, request.Value, previous, next) is { } problem
        )
        {
            return Result<MeterReadingRowDto>.Failure(
                ApplicationErrors.Validation(problem.Field, problem.Message)
            );
        }

        var correction = original.Correct(
            request.ReadingDate,
            request.Value,
            request.Reason,
            previous,
            next,
            today
        );
        // The old reading stops being official before its correction takes the period slot.
        await context.SaveChangesAsync(cancellationToken);
        context.MeterReadings.Add(correction);
        await context.SaveChangesAsync(cancellationToken);
        return Result<MeterReadingRowDto>.Success(
            new MeterReadingRowDto(
                correction.Id,
                correction.MeterId,
                found.MeterCode.Value,
                correction.Context.ToCanonicalValue(),
                correction.ReadingDate,
                correction.Value,
                correction.Status.ToCanonicalValue(),
                correction.BillingPeriodId,
                correction.Reason,
                correction.SupersededById,
                correction.Created
            )
        );
    }
}

using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Billing.Meters.Commands.ReplaceMeter;

public sealed class ReplaceMeterCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider
) : IRequestHandler<ReplaceMeterCommand, Result<MeterChangedDto>>
{
    public async Task<Result<MeterChangedDto>> Handle(
        ReplaceMeterCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Meters.FindInPropertyAsync(
            request.PropertyId,
            request.MeterId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<MeterChangedDto>.Failure(loaded.Error);
        }
        var meter = loaded.Value;
        if (meter.Version != request.Version)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.Concurrency());
        }
        if (meter.Status != MeterStatus.Active)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.Lifecycle());
        }
        // Every Meter is created with a reading, so an active one always has a latest reading.
        var latest = (
            await context.MeterReadings.LatestOfficialAsync(meter.Id, cancellationToken)
        )!;
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        if (request.ReplacementDate > today || request.ReplacementDate < latest.ReadingDate)
        {
            return Result<MeterChangedDto>.Failure(
                MeterErrors.ReadingDateInvalid(MeterFields.ReplacementDate, latest.ReadingDate)
            );
        }
        if (request.FinalReadingValue < latest.Value)
        {
            return Result<MeterChangedDto>.Failure(
                MeterErrors.ReadingBelowPrevious(MeterFields.FinalReadingValue, latest.Value)
            );
        }

        var (replacement, finalReading, initialReading) = meter.Replace(
            request.Code,
            request.Serial,
            request.Note,
            request.ReplacementDate,
            request.FinalReadingValue,
            request.InitialReadingValue,
            latest,
            today
        );
        context.MeterReadings.Add(finalReading);
        context.SetOriginalVersion(meter, request.Version);
        // The old coverage must be inactive before the new Meter takes the same Rooms.
        await context.SaveChangesAsync(cancellationToken);
        context.Meters.Add(replacement);
        context.MeterReadings.Add(initialReading);
        await context.SaveChangesAsync(cancellationToken);
        return Result<MeterChangedDto>.Success(replacement.ToChangedDto());
    }
}

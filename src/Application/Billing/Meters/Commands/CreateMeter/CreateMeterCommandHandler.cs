using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Billing.Meters.Commands.CreateMeter;

public sealed class CreateMeterCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    TimeProvider timeProvider
) : IRequestHandler<CreateMeterCommand, Result<MeterChangedDto>>
{
    public async Task<Result<MeterChangedDto>> Handle(
        CreateMeterCommand request,
        CancellationToken cancellationToken
    )
    {
        var utility = MeterValueExtensions.ParseUtility(request.Utility);
        var roomFound = await context.Rooms.AnyAsync(
            room => room.Id == request.RoomId && room.PropertyId == request.PropertyId,
            cancellationToken
        );
        if (!roomFound)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.RoomInvalid());
        }
        var taken = await context.Meters.AnyAsync(
            meter =>
                meter.RoomId == request.RoomId
                && meter.Utility == utility
                && meter.Status == MeterStatus.Active,
            cancellationToken
        );
        if (taken)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.CoverageConflict());
        }
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        if (request.InitialReadingDate > today)
        {
            return Result<MeterChangedDto>.Failure(
                MeterErrors.ReadingDateInvalid(MeterFields.InitialReadingDate, null)
            );
        }

        var (meter, initial) = Meter.Create(
            request.PropertyId,
            request.RoomId,
            request.Code,
            request.Serial,
            request.Note,
            utility,
            request.InitialReadingDate,
            request.InitialReadingValue,
            today
        );
        context.Meters.Add(meter);
        context.MeterReadings.Add(initial);
        audit.Resource(meter.Id);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<MeterChangedDto>.Success(meter.ToChangedDto());
    }
}

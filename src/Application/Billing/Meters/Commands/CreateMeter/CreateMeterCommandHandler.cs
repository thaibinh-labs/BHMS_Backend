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
        var kind = MeterValueExtensions.ParseKind(request.Kind);
        var roomIds = request.RoomIds.ToArray();
        var found = await context.Rooms.CountAsync(
            room => room.PropertyId == request.PropertyId && roomIds.Contains(room.Id),
            cancellationToken
        );
        if (found != roomIds.Length)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.CoverageInvalid());
        }
        var taken = await context.MeterRooms.AnyAsync(
            room =>
                room.IsActive
                && room.Utility == utility
                && room.Kind == kind
                && roomIds.Contains(room.RoomId),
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
            request.Code,
            request.Serial,
            request.Note,
            utility,
            kind,
            roomIds,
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

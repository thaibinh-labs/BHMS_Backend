using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Billing.Meters.Commands.SetMeterStatus;

public sealed class SetMeterStatusCommandHandler(IApplicationDbContext context, IAuditScope audit)
    : IRequestHandler<SetMeterStatusCommand, Result<MeterChangedDto>>
{
    public async Task<Result<MeterChangedDto>> Handle(
        SetMeterStatusCommand request,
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
        if ((meter.Status == MeterStatus.Active) == request.IsActive)
        {
            // Already in the requested state: no change and no audit.
            audit.Skip();
            return Result<MeterChangedDto>.Success(meter.ToChangedDto());
        }
        if (request.IsActive)
        {
            var roomIds = meter.Rooms.Select(room => room.RoomId).ToArray();
            var taken = await context.MeterRooms.AnyAsync(
                room =>
                    room.IsActive
                    && room.MeterId != meter.Id
                    && room.Utility == meter.Utility
                    && room.Kind == meter.Kind
                    && roomIds.Contains(room.RoomId),
                cancellationToken
            );
            if (taken)
            {
                return Result<MeterChangedDto>.Failure(MeterErrors.CoverageConflict());
            }
        }

        var transition = request.IsActive ? meter.Reactivate() : meter.Deactivate();
        if (transition != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.Lifecycle());
        }
        context.SetOriginalVersion(meter, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<MeterChangedDto>.Success(meter.ToChangedDto());
    }
}

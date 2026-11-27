using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;

public sealed class SetRoomStatusCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IMapper mapper
) : IRequestHandler<SetRoomStatusCommand, Result<RoomDto>>
{
    public async Task<Result<RoomDto>> Handle(SetRoomStatusCommand request, CancellationToken token)
    {
        var loaded = await context.Rooms.FindInPropertyAsync(
            request.PropertyId,
            request.RoomId,
            token
        );
        if (loaded.IsFailure)
        {
            return Result<RoomDto>.Failure(loaded.Error);
        }
        var room = loaded.Value;
        if (room.Version != request.Version)
        {
            return Result<RoomDto>.Failure(
                ApplicationErrors.Concurrency(denialReason: AuditReasonCode.RoomConcurrencyConflict)
            );
        }
        if (request.Reactivate)
        {
            var branch = await RoomRules.ValidateActiveBranchAsync(
                context,
                room.PropertyId,
                room.BuildingId,
                room.FloorId,
                token
            );
            if (branch.IsFailure)
            {
                return Result<RoomDto>.Failure(branch.Error);
            }
        }
        var before = room.Status.ToCanonicalValue();
        var transition = request.Reactivate ? room.Reactivate() : room.Deactivate();
        if (transition != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<RoomDto>.Failure(RoomErrors.InvalidTransition());
        }
        context.SetOriginalVersion(room, request.Version);
        audit.Resource(room.Id, room.Code.Value);
        audit.Change([RoomAuditDefinitions.Status.Change(before, room.Status.ToCanonicalValue())]);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<RoomDto>.Success(mapper.Map<RoomDto>(room));
    }
}

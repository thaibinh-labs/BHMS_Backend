using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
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

        if ((room.Status != RoomStatus.Inactive) == request.IsActive)
        {
            // Already in the requested state: no change and no audit.
            audit.Skip();
            return Result<RoomDto>.Success(mapper.Map<RoomDto>(room));
        }
        if (request.IsActive)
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
        var transition = request.IsActive ? room.Reactivate() : room.Deactivate();
        if (transition != LifecycleTransitionOutcome.Succeeded)
        {
            return Result<RoomDto>.Failure(RoomErrors.InvalidTransition());
        }
        context.SetOriginalVersion(room, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<RoomDto>.Success(mapper.Map<RoomDto>(room));
    }
}

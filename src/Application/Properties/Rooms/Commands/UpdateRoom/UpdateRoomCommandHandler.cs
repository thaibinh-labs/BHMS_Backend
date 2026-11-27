using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;

public sealed class UpdateRoomCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit,
    IMapper mapper
) : IRequestHandler<UpdateRoomCommand, Result<RoomDto>>
{
    public async Task<Result<RoomDto>> Handle(UpdateRoomCommand request, CancellationToken token)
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
        var branch = await RoomRules.ValidateActiveBranchAsync(
            context,
            room.PropertyId,
            request.BuildingId,
            request.FloorId,
            token
        );
        if (branch.IsFailure)
        {
            return Result<RoomDto>.Failure(branch.Error);
        }
        var before = RoomDetailsAuditSnapshot.Capture(room);
        room.UpdateDetails(
            request.TypeLabel,
            request.Area,
            Money.Create(request.CurrentRentalAmount),
            request.Capacity,
            request.BuildingId,
            request.FloorId
        );
        var changes = before.ChangesTo(RoomDetailsAuditSnapshot.Capture(room));
        context.SetOriginalVersion(room, request.Version);
        audit.Change(changes);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<RoomDto>.Success(mapper.Map<RoomDto>(room));
    }
}

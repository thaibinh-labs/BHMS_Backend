using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;

public sealed class CreateRoomCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IMapper mapper,
    ICurrentAccess access
) : IRequestHandler<CreateRoomCommand, Result<RoomDto>>
{
    public async Task<Result<RoomDto>> Handle(CreateRoomCommand request, CancellationToken token)
    {
        var branch = await RoomRules.ValidateActiveBranchAsync(
            context,
            request.PropertyId,
            request.BuildingId,
            request.FloorId,
            token
        );
        if (branch.IsFailure)
        {
            return Result<RoomDto>.Failure(branch.Error);
        }

        var room = Room.Create(
            request.PropertyId,
            request.BuildingId,
            request.FloorId,
            request.Code,
            request.TypeLabel,
            request.Area,
            Money.Create(request.CurrentRentalAmount),
            request.Capacity,
            RoomStatusExtensions.FromCanonicalValue(request.Status)
        );
        context.Rooms.Add(room);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                room.Id,
                room.PropertyId,
                [
                    RoomAuditDefinitions.Code.Change(null, room.Code.Value),
                    RoomAuditDefinitions.Status.Change(null, room.Status.ToCanonicalValue()),
                ]
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(token);
        return Result<RoomDto>.Success(mapper.Map<RoomDto>(room));
    }
}

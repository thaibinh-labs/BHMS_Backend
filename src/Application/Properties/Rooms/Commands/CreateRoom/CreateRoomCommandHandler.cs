using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy;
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
        var parent = await HierarchyQueries.LoadPropertyAsync(context, request.PropertyId, token);
        if (parent.IsFailure)
        {
            return Result<RoomDto>.Failure(parent.Error);
        }
        var property = parent.Value;
        Building? building = null;
        Floor? floor = null;
        if (request.BuildingId is { } buildingId)
        {
            building = await context.Buildings.SingleOrDefaultAsync(
                candidate => candidate.Id == buildingId && candidate.PropertyId == property.Id,
                token
            );
            if (building is null)
            {
                return Result<RoomDto>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Building,
                        buildingId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
        }
        if (request.FloorId is { } floorId)
        {
            floor = await context.Floors.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == floorId
                    && candidate.PropertyId == property.Id
                    && candidate.BuildingId == request.BuildingId,
                token
            );
            if (floor is null)
            {
                return Result<RoomDto>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Floor,
                        floorId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
        }
        if (
            property.Status != PropertyStatus.Active
            || (building is not null && building.Status != PropertyStatus.Active)
            || (floor is not null && floor.Status != PropertyStatus.Active)
        )
        {
            return Result<RoomDto>.Failure(RoomErrors.AncestorsInactive());
        }

        var room = Room.Create(
            property.Id,
            building?.Id,
            floor?.Id,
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
                property.Id,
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

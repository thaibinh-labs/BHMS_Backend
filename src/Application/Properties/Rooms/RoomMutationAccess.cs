using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms;

internal static class RoomMutationAccess
{
    internal static async Task<Result<Room>> LoadAsync(
        IApplicationDbContext context,
        IAccessService access,
        MutationAttempt attempt,
        Guid actorId,
        IAuditedRequest request,
        Guid propertyId,
        Guid roomId,
        CancellationToken token
    )
    {
        var parent = await HierarchyMutationAccess.LoadPropertyAsync(
            context,
            access,
            attempt,
            actorId,
            request,
            propertyId,
            token
        );
        if (parent.IsFailure)
        {
            return Result<Room>.Failure(parent.Error);
        }
        var room = await context.Rooms.SingleOrDefaultAsync(
            candidate => candidate.Id == roomId && candidate.PropertyId == parent.Value.Id,
            token
        );
        return room is null
            ? Result<Room>.Failure(
                ApplicationErrors.NotFound("Room", roomId, AuditReasonCode.TargetNotFound)
            )
            : Result<Room>.Success(room);
    }

    internal static async Task<Result> ValidateActiveBranchAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid? buildingId,
        Guid? floorId,
        CancellationToken token
    )
    {
        var property = await context.Properties.SingleAsync(
            parent => parent.Id == propertyId,
            token
        );
        Building? building = null;
        Floor? floor = null;
        if (buildingId is { } selectedBuilding)
        {
            building = await context.Buildings.SingleOrDefaultAsync(
                parent => parent.Id == selectedBuilding && parent.PropertyId == propertyId,
                token
            );
            if (building is null)
            {
                return Result.Failure(
                    ApplicationErrors.NotFound(
                        "Building",
                        selectedBuilding,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
        }
        if (floorId is { } selectedFloor)
        {
            floor = await context.Floors.SingleOrDefaultAsync(
                parent =>
                    parent.Id == selectedFloor
                    && parent.PropertyId == propertyId
                    && parent.BuildingId == buildingId,
                token
            );
            if (floor is null)
            {
                return Result.Failure(
                    ApplicationErrors.NotFound(
                        "Floor",
                        selectedFloor,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
        }
        return
            property.Status != PropertyStatus.Active
            || (building is not null && building.Status != PropertyStatus.Active)
            || (floor is not null && floor.Status != PropertyStatus.Active)
            ? Result.Failure(
                ApplicationErrors.Lifecycle(
                    "All selected Room ancestors must be active.",
                    AuditReasonCode.HierarchyParentInactive
                )
            )
            : Result.Success();
    }
}

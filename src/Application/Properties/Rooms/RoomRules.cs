using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms;

/// <summary>Business checks shared by the Room commands.</summary>
internal static class RoomRules
{
    /// <summary>The Property and the chosen Building and Floor exist under it and are active.</summary>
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
                        ResourceNames.Building,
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
                        ResourceNames.Floor,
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
            ? Result.Failure(RoomErrors.AncestorsInactive())
            : Result.Success();
    }
}

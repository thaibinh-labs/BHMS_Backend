using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy;

/// <summary>Loads a Building or Floor tracked, found only under the route Property.</summary>
internal static class HierarchyQueries
{
    internal static async Task<Result<Building>> FindInPropertyAsync(
        this IQueryable<Building> buildings,
        Guid propertyId,
        Guid buildingId,
        CancellationToken cancellationToken
    )
    {
        var building = await buildings.SingleOrDefaultAsync(
            candidate => candidate.Id == buildingId && candidate.PropertyId == propertyId,
            cancellationToken
        );
        return building is null
            ? Result<Building>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Building,
                    buildingId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Building>.Success(building);
    }

    internal static async Task<Result<Floor>> FindInPropertyAsync(
        this IQueryable<Floor> floors,
        Guid propertyId,
        Guid buildingId,
        Guid floorId,
        CancellationToken cancellationToken
    )
    {
        var floor = await floors.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == floorId
                && candidate.PropertyId == propertyId
                && candidate.BuildingId == buildingId,
            cancellationToken
        );
        return floor is null
            ? Result<Floor>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Floor,
                    floorId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Floor>.Success(floor);
    }
}

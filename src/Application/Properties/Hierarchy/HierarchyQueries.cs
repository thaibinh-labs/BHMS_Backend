using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy;

internal static class HierarchyQueries
{
    internal static async Task<Result<Property>> LoadPropertyAsync(
        IApplicationDbContext context,
        Guid propertyId,
        CancellationToken cancellationToken
    )
    {
        var property = await context.Properties.SingleOrDefaultAsync(
            candidate => candidate.Id == propertyId,
            cancellationToken
        );
        return property is null
            ? Result<Property>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Property,
                    propertyId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Property>.Success(property);
    }

    internal static async Task<Result<(Property Property, Building Building)>> LoadBuildingAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid buildingId,
        CancellationToken cancellationToken
    )
    {
        var parent = await LoadPropertyAsync(context, propertyId, cancellationToken);
        if (parent.IsFailure)
        {
            return Result<(Property, Building)>.Failure(parent.Error);
        }
        var building = await context.Buildings.SingleOrDefaultAsync(
            candidate => candidate.Id == buildingId && candidate.PropertyId == parent.Value.Id,
            cancellationToken
        );
        return building is null
            ? Result<(Property, Building)>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Building,
                    buildingId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<(Property, Building)>.Success((parent.Value, building));
    }
}

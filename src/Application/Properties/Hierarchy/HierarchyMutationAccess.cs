using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy;

internal static class HierarchyMutationAccess
{
    internal static async Task<Result<Property>> LoadPropertyAsync(
        IApplicationDbContext context,
        IAccessService accessService,
        MutationAttempt attempt,
        Guid actorId,
        IAuditedRequest request,
        Guid propertyId,
        CancellationToken cancellationToken
    )
    {
        MutationAudit.Capture(
            attempt,
            request,
            new AuditActorSnapshot(AuditActorKind.User, actorId, [], []),
            request.AuditResourceId,
            propertyId
        );
        var access = await accessService.GetPropertyAccessAsync(
            actorId,
            propertyId,
            cancellationToken
        );
        if (access.IsFailure)
        {
            return Result<Property>.Failure(access.Error);
        }
        attempt.AuditContext = attempt.AuditContext! with
        {
            Actor = access.Value.ToAuditActor(actorId),
        };
        if (!access.Value.EffectiveCapabilities.Contains(Capabilities.PropertyManage))
        {
            return Result<Property>.Failure(
                ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
            );
        }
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
        IAccessService accessService,
        MutationAttempt attempt,
        Guid actorId,
        IAuditedRequest request,
        Guid propertyId,
        Guid buildingId,
        CancellationToken cancellationToken
    )
    {
        var parent = await LoadPropertyAsync(
            context,
            accessService,
            attempt,
            actorId,
            request,
            propertyId,
            cancellationToken
        );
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

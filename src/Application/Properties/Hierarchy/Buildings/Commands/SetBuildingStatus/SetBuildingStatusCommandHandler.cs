using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

public sealed class SetBuildingStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<SetBuildingStatusCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        SetBuildingStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<BuildingDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        await using var transaction = await context.BeginSerializableTransactionAsync(
            cancellationToken
        );
        var actor = new AuditActorSnapshot(AuditActorKind.User, actorId, [], []);
        var failureHandlingStarted = false;

        try
        {
            var access = await accessService.GetPropertyAccessAsync(
                actorId,
                request.PropertyId,
                cancellationToken
            );
            if (access.IsFailure)
            {
                return await RejectAsync(access.Error);
            }
            actor = access.Value.ToAuditActor(actorId);
            if (!access.Value.EffectiveCapabilities.Contains(Capabilities.PropertyManage))
            {
                return await RejectAsync(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
            }

            var property = await context.Properties.SingleOrDefaultAsync(
                candidate => candidate.Id == request.PropertyId,
                cancellationToken
            );
            if (property is null)
            {
                return await RejectAsync(
                    ApplicationErrors.NotFound(
                        "Property",
                        request.PropertyId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            var building = await context.Buildings.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.BuildingId && candidate.PropertyId == property.Id,
                cancellationToken
            );
            if (building is null)
            {
                return await RejectAsync(
                    ApplicationErrors.NotFound(
                        "Building",
                        request.BuildingId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            if (building.Version != request.Version)
            {
                return await ConcurrencyAsync();
            }

            if (request.Reactivate && (property.Status != PropertyStatus.Active))
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "The parent Property must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            if (
                !request.Reactivate
                && await context.Floors.AnyAsync(
                    floor =>
                        floor.PropertyId == property.Id
                        && floor.BuildingId == building.Id
                        && floor.Status == PropertyStatus.Active,
                    cancellationToken
                )
            )
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "Active Floors prevent Building deactivation.",
                        AuditReasonCode.HierarchyActiveDescendants
                    )
                );
            }

            var beforeStatus = building.Status.ToCanonicalValue();
            var transition = request.Reactivate ? building.Reactivate() : building.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "The Building cannot make the requested transition.",
                        AuditReasonCode.BuildingLifecycleConflict
                    )
                );
            }
            context.SetOriginalBuildingVersion(building, request.Version);
            var changes = BuildingAuditEvents.StatusChanged(
                beforeStatus,
                building.Status.ToCanonicalValue()
            );
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    building.Id,
                    property.Id,
                    changes,
                    businessReason: request.Reason.Trim(),
                    resourceReference: building.Code.Value
                )
            );
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result<BuildingDto>.Success(mapper.Map<BuildingDto>(building));
        }
        catch (Exception exception)
            when (!failureHandlingStarted
                && (
                    exception is DbUpdateConcurrencyException
                    || databaseExceptionClassifier.IsSerializationFailure(exception)
                )
            )
        {
            return await ConcurrencyAsync();
        }

        Task<Result<BuildingDto>> RejectAsync(ApplicationError error)
        {
            // Independent audit failures must not be reclassified by the business database catches.
            failureHandlingStarted = true;
            return HierarchyDenial.RejectAsync<BuildingDto>(
                context,
                transaction,
                auditService,
                actor,
                request,
                error,
                cancellationToken
            );
        }

        async Task<Result<BuildingDto>> ConcurrencyAsync()
        {
            failureHandlingStarted = true;
            await PropertyMutationRejection.RollbackAsync(context, transaction, cancellationToken);
            var scope = await accessService.GetPropertyScopeAsync(
                actorId,
                Capabilities.PropertyManage,
                cancellationToken
            );
            var propertyIds = scope.PropertyIds.ToArray();
            var currentVersion = await context
                .Buildings.AsNoTracking()
                .Where(candidate =>
                    candidate.Id == request.BuildingId
                    && candidate.PropertyId == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.PropertyId))
                )
                .Select(candidate => (uint?)candidate.Version)
                .SingleOrDefaultAsync(cancellationToken);
            return Result<BuildingDto>.Failure(
                currentVersion is null
                    ? ApplicationErrors.NotFound("Building", request.BuildingId)
                    : PropertyErrors.Concurrency(
                        "The hierarchy changed. Reload and retry.",
                        currentVersion
                    )
            );
        }
    }
}

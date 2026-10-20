using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;

public sealed class SetFloorStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<SetFloorStatusCommand, Result<FloorDto>>
{
    public async Task<Result<FloorDto>> Handle(
        SetFloorStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<FloorDto>.Failure(ApplicationErrors.Unauthenticated());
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

            var floor = await context.Floors.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.FloorId
                    && candidate.PropertyId == property.Id
                    && candidate.BuildingId == building.Id,
                cancellationToken
            );
            if (floor is null)
            {
                return await RejectAsync(
                    ApplicationErrors.NotFound(
                        "Floor",
                        request.FloorId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            if (floor.Version != request.Version)
            {
                return await ConcurrencyAsync();
            }

            if (
                request.Reactivate
                && (
                    property.Status != PropertyStatus.Active
                    || building.Status != PropertyStatus.Active
                )
            )
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "The parent Property and Building must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            var beforeStatus = floor.Status.ToCanonicalValue();
            var transition = request.Reactivate ? floor.Reactivate() : floor.Deactivate();
            if (transition != LifecycleTransitionOutcome.Succeeded)
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "The Floor cannot make the requested transition.",
                        AuditReasonCode.FloorLifecycleConflict
                    )
                );
            }
            context.SetOriginalFloorVersion(floor, request.Version);
            var changes = FloorAuditEvents.StatusChanged(
                beforeStatus,
                floor.Status.ToCanonicalValue()
            );
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    floor.Id,
                    property.Id,
                    changes,
                    businessReason: request.Reason.Trim(),
                    resourceReference: floor.Code.Value
                )
            );
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result<FloorDto>.Success(mapper.Map<FloorDto>(floor));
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

        Task<Result<FloorDto>> RejectAsync(ApplicationError error)
        {
            // Independent audit failures must not be reclassified by the business database catches.
            failureHandlingStarted = true;
            return HierarchyDenial.RejectAsync<FloorDto>(
                context,
                transaction,
                auditService,
                actor,
                request,
                error,
                cancellationToken
            );
        }

        async Task<Result<FloorDto>> ConcurrencyAsync()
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
                .Floors.AsNoTracking()
                .Where(candidate =>
                    candidate.Id == request.FloorId
                    && candidate.PropertyId == request.PropertyId
                    && candidate.BuildingId == request.BuildingId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.PropertyId))
                )
                .Select(candidate => (uint?)candidate.Version)
                .SingleOrDefaultAsync(cancellationToken);
            return Result<FloorDto>.Failure(
                currentVersion is null
                    ? ApplicationErrors.NotFound("Floor", request.FloorId)
                    : PropertyErrors.Concurrency(
                        "The hierarchy changed. Reload and retry.",
                        currentVersion
                    )
            );
        }
    }
}

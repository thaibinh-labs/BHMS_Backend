using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;

public sealed class UpdateBuildingCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IMapper mapper
) : IRequestHandler<UpdateBuildingCommand, Result<BuildingDto>>
{
    public async Task<Result<BuildingDto>> Handle(
        UpdateBuildingCommand request,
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

            if (property.Status != PropertyStatus.Active)
            {
                return await RejectAsync(
                    ApplicationErrors.Lifecycle(
                        "The parent Property must be active.",
                        AuditReasonCode.HierarchyParentInactive
                    )
                );
            }

            var beforeName = building.Name;
            building.UpdateDetails(request.Name);
            var changes = BuildingAuditEvents.Updated(beforeName, building.Name);
            context.SetOriginalBuildingVersion(building, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    actor,
                    building.Id,
                    property.Id,
                    changes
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

using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

public sealed class SetBuildingStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<SetBuildingStatusCommand, BuildingDto>
{
    public async Task<BuildingDto> Handle(SetBuildingStatusCommand request, CancellationToken cancellationToken)
    {
        var actorId = currentUser.Id ?? throw new UnauthorizedAccessException();
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
        var actor = new AuditActorSnapshot(
            AuditActorKind.User,
            actorId,
            [],
            []);
        var denialReason = AuditReasonCode.BuildingLifecycleConflict;

        try
        {
            var access = await accessService.GetPropertyAccessAsync(actorId, request.PropertyId, cancellationToken);
            actor = access.ToAuditActor(actorId);

            if (!access.EffectiveCapabilities.Contains(Capabilities.PropertyManage))
            {
                throw new ForbiddenAccessException();
            }

            var property = await context.Properties.SingleOrDefaultAsync(
                candidate => candidate.Id == request.PropertyId, cancellationToken)
                ?? throw new NotFoundException("Property", request.PropertyId.ToString("D"));

            var building = await context.Buildings.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.BuildingId && candidate.PropertyId == property.Id,
                cancellationToken)
                ?? throw new NotFoundException("Building", request.BuildingId.ToString("D"));

            if (building.Version != request.Version)
            {
                throw new DbUpdateConcurrencyException();
            }

            if (request.Reactivate && property.Status != PropertyStatus.Active)
            {
                denialReason = AuditReasonCode.HierarchyParentInactive;
                throw new ConflictException(ConflictKind.Lifecycle, "The parent Property must be active.");
            }

            var beforeStatus = building.Status.ToCanonicalValue();

            if (!request.Reactivate
                && await context.Floors.AnyAsync(
                    floor =>
                    floor.PropertyId == property.Id && floor.BuildingId == building.Id
                        && floor.Status == PropertyStatus.Active,
                    cancellationToken))
            {
                denialReason = AuditReasonCode.HierarchyActiveDescendants;
                throw new ConflictException(ConflictKind.Lifecycle, "Active Floors prevent Building deactivation.");
            }

            try
            {
                if (request.Reactivate)
                {
                    building.Reactivate();
                }
                else
                {
                    building.Deactivate();
                }
            }
            catch (InvalidOperationException)
            {
                throw new ConflictException(ConflictKind.Lifecycle, "The Building cannot make the requested transition.");
            }

            context.SetOriginalBuildingVersion(building, request.Version);
            var changes = BuildingAuditEvents.StatusChanged(beforeStatus, building.Status.ToCanonicalValue());
            auditService.StageSucceeded(AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                building.Id,
                property.Id,
                changes,
                businessReason: request.Reason.Trim(),
                resourceReference: building.Code.Value));
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new BuildingDto(
                building.Id,
                property.Id,
                building.Code.Value,
                building.Name,
                building.Status.ToCanonicalValue(),
                building.Version);
        }
        catch (NotFoundException)
        {
            await HierarchyDenial.WriteAsync(
                transaction,
                auditService,
                actor,
                request,
                AuditReasonCode.TargetNotFound,
                cancellationToken);
            throw;
        }
        catch (ForbiddenAccessException)
        {
            await HierarchyDenial.WriteAsync(
                transaction,
                auditService,
                actor,
                request,
                AuditReasonCode.MissingCapability,
                cancellationToken);
            throw;
        }
        catch (ConflictException exception) when (exception.Kind == ConflictKind.Lifecycle)
        {
            await HierarchyDenial.WriteAsync(
                transaction,
                auditService,
                actor,
                request,
                denialReason,
                cancellationToken);
            throw;
        }
        catch (Exception exception) when (exception is DbUpdateConcurrencyException
            || databaseExceptionClassifier.IsSerializationFailure(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            var scope = await accessService.GetPropertyScopeAsync(actorId, Capabilities.PropertyManage, cancellationToken);
            var propertyIds = scope.PropertyIds.ToArray();
            var currentVersion = await context.Buildings.AsNoTracking()
                .Where(candidate => candidate.Id == request.BuildingId && candidate.PropertyId == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.PropertyId)))
                .Select(candidate => (uint?)candidate.Version).SingleOrDefaultAsync(cancellationToken);

            if (currentVersion is null)
            {
                throw new NotFoundException("Building", request.BuildingId.ToString("D"));
            }

            throw new ConflictException(
                ConflictKind.Concurrency,
                "The hierarchy changed. Reload and retry.",
                currentVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}

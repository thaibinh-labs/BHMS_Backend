using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;

public sealed class SetFloorStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<SetFloorStatusCommand, FloorDto>
{
    public async Task<FloorDto> Handle(SetFloorStatusCommand request, CancellationToken cancellationToken)
    {
        var actorId = currentUser.Id ?? throw new UnauthorizedAccessException();
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
        var actor = new AuditActorSnapshot(
            AuditActorKind.User,
            actorId,
            [],
            []);
        var denialReason = AuditReasonCode.FloorLifecycleConflict;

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

            var floor = await context.Floors.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.FloorId && candidate.PropertyId == property.Id
                        && candidate.BuildingId == building.Id,
                cancellationToken)
                ?? throw new NotFoundException("Floor", request.FloorId.ToString("D"));

            if (floor.Version != request.Version)
            {
                throw new DbUpdateConcurrencyException();
            }

            if (request.Reactivate
                && (property.Status != PropertyStatus.Active || building.Status != PropertyStatus.Active))
            {
                denialReason = AuditReasonCode.HierarchyParentInactive;
                throw new ConflictException(ConflictKind.Lifecycle, "The parent Property and Building must be active.");
            }

            var beforeStatus = floor.Status.ToCanonicalValue();

            try
            {
                if (request.Reactivate)
                {
                    floor.Reactivate();
                }
                else
                {
                    floor.Deactivate();
                }
            }
            catch (InvalidOperationException)
            {
                throw new ConflictException(ConflictKind.Lifecycle, "The Floor cannot make the requested transition.");
            }

            context.SetOriginalFloorVersion(floor, request.Version);
            var changes = FloorAuditEvents.StatusChanged(beforeStatus, floor.Status.ToCanonicalValue());
            auditService.StageSucceeded(AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                floor.Id,
                property.Id,
                changes,
                businessReason: request.Reason.Trim(),
                resourceReference: floor.Code.Value));
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new FloorDto(
                floor.Id,
                property.Id,
                building.Id,
                floor.Code.Value,
                floor.Name,
                floor.DisplayOrder,
                floor.Status.ToCanonicalValue(),
                floor.Version);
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
            var currentVersion = await context.Floors.AsNoTracking()
                .Where(candidate => candidate.Id == request.FloorId && candidate.PropertyId == request.PropertyId
                    && candidate.BuildingId == request.BuildingId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.PropertyId)))
                .Select(candidate => (uint?)candidate.Version).SingleOrDefaultAsync(cancellationToken);

            if (currentVersion is null)
            {
                throw new NotFoundException("Floor", request.FloorId.ToString("D"));
            }

            throw new ConflictException(
                ConflictKind.Concurrency,
                "The hierarchy changed. Reload and retry.",
                currentVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}

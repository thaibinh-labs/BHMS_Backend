using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

public sealed class CreateFloorCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<CreateFloorCommand, FloorDto>
{
    public async Task<FloorDto> Handle(CreateFloorCommand request, CancellationToken cancellationToken)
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

            if (property.Status != PropertyStatus.Active || building.Status != PropertyStatus.Active)
            {
                denialReason = AuditReasonCode.HierarchyParentInactive;
                throw new ConflictException(ConflictKind.Lifecycle, "The parent Property and Building must be active.");
            }

            var floor = Floor.Create(
                property.Id,
                building.Id,
                request.Code,
                request.Name,
                request.DisplayOrder);
            context.Floors.Add(floor);
            var changes = FloorAuditEvents.Created(floor.Code.Value, "active");
            auditService.StageSucceeded(AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                floor.Id,
                property.Id,
                changes));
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
        catch (Exception exception) when (databaseExceptionClassifier.IsUniqueConstraintViolation(
            exception, DatabaseConstraintNames.FloorNormalizedCodeUnique))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConflictException(
                ConflictKind.Duplicate,
                "A Floor with the same code already exists in this Building.");
        }
        catch (Exception exception) when (exception is DbUpdateConcurrencyException
            || databaseExceptionClassifier.IsSerializationFailure(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            throw new ConflictException(ConflictKind.Concurrency, "The hierarchy changed. Reload and retry.");
        }
    }
}

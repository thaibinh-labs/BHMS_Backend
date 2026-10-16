using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

public sealed class CreateBuildingCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<CreateBuildingCommand, BuildingDto>
{
    public async Task<BuildingDto> Handle(CreateBuildingCommand request, CancellationToken cancellationToken)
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

            if (property.Status != PropertyStatus.Active)
            {
                denialReason = AuditReasonCode.HierarchyParentInactive;
                throw new ConflictException(ConflictKind.Lifecycle, "The parent Property must be active.");
            }

            var building = Building.Create(property.Id, request.Code, request.Name);
            context.Buildings.Add(building);
            var changes = BuildingAuditEvents.Created(building.Code.Value, "active");
            auditService.StageSucceeded(AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                building.Id,
                property.Id,
                changes));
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
        catch (Exception exception) when (databaseExceptionClassifier.IsUniqueConstraintViolation(
            exception, DatabaseConstraintNames.BuildingNormalizedCodeUnique))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConflictException(
                ConflictKind.Duplicate,
                "A Building with the same code already exists in this Property.");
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

using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

public sealed class SetPropertyStatusCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<SetPropertyStatusCommand, PropertyStatusResult>
{
    public async Task<PropertyStatusResult> Handle(
        SetPropertyStatusCommand request,
        CancellationToken cancellationToken)
    {
        var actorId = currentUser.Id ?? throw new UnauthorizedAccessException();

        // The serializable boundary protects the scope, lifecycle, and version check from concurrent mutations.
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);

        try
        {
            var actor = await accessService.GetAccessSnapshotAsync(actorId, cancellationToken);

            if (!actor.Capabilities.Contains(Capabilities.PropertyCreate)
                || !await accessService.HasGlobalPropertyAccessAsync(actorId, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                var reasonCode = actor.Capabilities.Contains(Capabilities.PropertyCreate)
                    ? AuditReasonCode.GlobalPropertyScopeRequired
                    : AuditReasonCode.MissingCapability;
                await auditService.WriteDeniedAsync(
                    AuditEventFactory.Denied(
                        request.AuditOperation,
                        actor,
                        request.PropertyId,
                        null,
                        reasonCode),
                    cancellationToken);
                throw new ForbiddenAccessException();
            }

            var scope = await scopeResolver.ResolveAsync(actorId, cancellationToken);
            var propertyIds = scope.PropertyIds.ToArray();
            var property = await context.Properties.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.PropertyId
                        && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)),
                cancellationToken);

            if (property is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                await auditService.WriteDeniedAsync(
                    AuditEventFactory.Denied(
                        request.AuditOperation,
                        actor,
                        request.PropertyId,
                        null,
                        AuditReasonCode.TargetNotFound),
                    cancellationToken);
                throw new NotFoundException("Property", request.PropertyId.ToString("D"));
            }

            var beforeStatus = property.Status.ToCanonicalValue();
            var reason = request.Reason.Trim();

            try
            {
                if (request.Reactivate)
                {
                    property.Reactivate();
                }
                else
                {
                    if (await context.Buildings.AnyAsync(
                        building =>
                            building.PropertyId == property.Id && building.Status == PropertyStatus.Active,
                        cancellationToken)
                        || await context.Floors.AnyAsync(
                            floor =>
                            floor.PropertyId == property.Id && floor.Status == PropertyStatus.Active,
                            cancellationToken))
                    {
                        throw new InvalidOperationException("Active hierarchy descendants prevent Property deactivation.");
                    }

                    property.Deactivate();
                }
            }
            catch (InvalidOperationException)
            {
                await transaction.RollbackAsync(cancellationToken);
                await auditService.WriteDeniedAsync(
                    AuditEventFactory.Denied(
                        request.AuditOperation,
                        actor,
                        property.Id,
                        property.Id,
                        AuditReasonCode.PropertyLifecycleConflict),
                    cancellationToken);
                throw new ConflictException(
                    ConflictKind.Lifecycle,
                    "The Property cannot make the requested lifecycle transition.");
            }

            context.SetOriginalPropertyVersion(property, request.Version);
            auditService.StageSucceeded(AuditEventFactory.Succeeded(
                request.AuditOperation,
                actor,
                property.Id,
                property.Id,
                PropertyAuditEvents.StatusChanged(beforeStatus, property.Status.ToCanonicalValue()),
                businessReason: reason,
                resourceReference: property.Code.Value));

            try
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(cancellationToken);
                await transaction.DisposeAsync();
                var currentVersion = await context.Properties.AsNoTracking()
                    .Where(candidate => candidate.Id == request.PropertyId
                        && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)))
                    .Select(candidate => (uint?)candidate.Version)
                    .SingleOrDefaultAsync(cancellationToken);

                if (currentVersion is null)
                {
                    throw new NotFoundException("Property", request.PropertyId.ToString("D"));
                }

                throw new ConflictException(
                    ConflictKind.Concurrency,
                    "The Property changed after it was read. Reload and retry.",
                    currentVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return new PropertyStatusResult(
                property.Id,
                property.Code.Value,
                property.Status.ToCanonicalValue(),
                property.Version);
        }
        catch (Exception exception) when (databaseExceptionClassifier.IsSerializationFailure(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            var scope = await accessService.GetPropertyScopeAsync(actorId, Capabilities.PropertyCreate, cancellationToken);
            var propertyIds = scope.PropertyIds.ToArray();
            var currentVersion = await context.Properties.AsNoTracking()
                .Where(candidate => candidate.Id == request.PropertyId
                    && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)))
                .Select(candidate => (uint?)candidate.Version)
                .SingleOrDefaultAsync(cancellationToken);

            if (currentVersion is null)
            {
                throw new NotFoundException("Property", request.PropertyId.ToString("D"));
            }

            throw new ConflictException(
                ConflictKind.Concurrency,
                "The hierarchy changed. Reload and retry.",
                currentVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}

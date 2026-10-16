using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

public sealed class UpdatePropertyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<UpdatePropertyCommand, CreatePropertyResult>
{
    public async Task<CreatePropertyResult> Handle(
        UpdatePropertyCommand request,
        CancellationToken cancellationToken)
    {
        var actorId = currentUser.Id ?? throw new UnauthorizedAccessException();
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
        var access = await accessService.GetPropertyAccessAsync(actorId, request.PropertyId, cancellationToken);
        var actor = access.ToAuditActor(actorId);

        if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
        {
            await transaction.RollbackAsync(cancellationToken);
            await auditService.WriteDeniedAsync(
                AuditEventFactory.Denied(
                    request.AuditOperation,
                    actor,
                    request.PropertyId,
                    null,
                    AuditReasonCode.MissingCapability),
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

        var before = new PropertyDetailsAuditSnapshot(property.Name, property.Address, property.Description);
        property.UpdateDetails(request.Name, request.Address, request.Description);
        var after = new PropertyDetailsAuditSnapshot(property.Name, property.Address, property.Description);
        context.SetOriginalPropertyVersion(property, request.Version);
        var changes = PropertyAuditEvents.Updated(before, after);
        auditService.StageSucceeded(AuditEventFactory.Succeeded(
            request.AuditOperation,
            actor,
            property.Id,
            property.Id,
            changes));

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateConcurrencyException
            || databaseExceptionClassifier.IsSerializationFailure(exception))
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

        return new CreatePropertyResult(
            property.Id,
            property.Code.Value,
            property.Name,
            property.Address,
            property.Description,
            property.Status.ToCanonicalValue(),
            property.Version);
    }
}

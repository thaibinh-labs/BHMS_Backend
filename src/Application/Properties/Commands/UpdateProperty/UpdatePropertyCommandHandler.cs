using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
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
            await auditService.WriteDeniedAsync(new AuditEventDraft(actor, request.AuditAction,
                Capabilities.PropertyManage, request.AuditResourceType, request.PropertyId,
                null, null, Array.Empty<AuditFieldChange>(), AuditReasonCode.MissingCapability), cancellationToken);
            throw new ForbiddenAccessException();
        }
        var scope = await scopeResolver.ResolveAsync(actorId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var property = await context.Properties.SingleOrDefaultAsync(candidate =>
            candidate.Id == request.PropertyId
            && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)), cancellationToken);
        if (property is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            await auditService.WriteDeniedAsync(new AuditEventDraft(
                actor, request.AuditAction, Capabilities.PropertyManage, request.AuditResourceType,
                request.PropertyId, null, null, Array.Empty<AuditFieldChange>(), AuditReasonCode.TargetNotFound),
                cancellationToken);
            throw new NotFoundException("Property", request.PropertyId.ToString("D"));
        }

        var previousName = property.Name;
        var previousAddress = property.Address;
        var previousDescription = property.Description;
        property.UpdateDetails(request.Name, request.Address, request.Description);
        context.SetOriginalPropertyVersion(property, request.Version);
        var changes = new List<AuditFieldChange>();
        if (!string.Equals(previousName, property.Name, StringComparison.Ordinal))
        {
            changes.Add(new AuditFieldChange("Name", previousName, property.Name));
        }
        if (!string.Equals(previousAddress, property.Address, StringComparison.Ordinal))
        {
            changes.Add(new AuditFieldChange("Address", MinimizeOptionalValue(previousAddress),
                MinimizeOptionalValue(property.Address)));
        }
        if (!string.Equals(previousDescription, property.Description, StringComparison.Ordinal))
        {
            changes.Add(new AuditFieldChange("Description", MinimizeOptionalValue(previousDescription),
                MinimizeOptionalValue(property.Description)));
        }
        auditService.StageSucceeded(new AuditEventDraft(
            actor, request.AuditAction, Capabilities.PropertyManage, request.AuditResourceType,
            property.Id, property.Id, null, changes));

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
            throw new ConflictException(ConflictKind.Concurrency,
                "The Property changed after it was read. Reload and retry.",
                currentVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return new CreatePropertyResult(property.Id, property.Code.Value, property.Name,
            property.Address, property.Description, property.Status.ToCanonicalValue(), property.Version);
    }

    private static string MinimizeOptionalValue(string? value)
    {
        return value is null ? "unset" : "set";
    }
}

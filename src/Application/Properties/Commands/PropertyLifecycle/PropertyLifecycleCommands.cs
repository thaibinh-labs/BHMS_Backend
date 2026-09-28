using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Queries;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.PropertyLifecycle;

public interface IPropertyLifecycleCommand : IAuditedRequest
{
    Guid Id { get; }
    uint Version { get; }
    string Reason { get; }
    bool Activate { get; }
}

[Authorize(Capabilities.PropertyCreate)]
public sealed record DeactivatePropertyCommand(Guid Id, uint Version, string Reason)
    : IRequest<PropertyDto>, IPropertyLifecycleCommand
{
    public bool Activate => false;
    public string AuditAction => Common.Auditing.AuditAction.DeactivateProperty;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Property;
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => Id;
    public string? AuditWorkflowReference => null;
}

[Authorize(Capabilities.PropertyCreate)]
public sealed record ReactivatePropertyCommand(Guid Id, uint Version, string Reason)
    : IRequest<PropertyDto>, IPropertyLifecycleCommand
{
    public bool Activate => true;
    public string AuditAction => Common.Auditing.AuditAction.ReactivateProperty;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Property;
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => Id;
    public string? AuditWorkflowReference => null;
}

public sealed class DeactivatePropertyCommandValidator : AbstractValidator<DeactivatePropertyCommand>
{
    public DeactivatePropertyCommandValidator() => PropertyLifecycleValidation.Apply(this);
}

public sealed class ReactivatePropertyCommandValidator : AbstractValidator<ReactivatePropertyCommand>
{
    public ReactivatePropertyCommandValidator() => PropertyLifecycleValidation.Apply(this);
}

internal static class PropertyLifecycleValidation
{
    internal static void Apply<T>(AbstractValidator<T> validator)
        where T : IPropertyLifecycleCommand
    {
        validator.RuleFor(command => command.Reason)
            .Cascade(CascadeMode.Stop)
            .Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithMessage("Reason is required.")
            .Must(reason => reason.Trim().Length <= 500)
            .WithMessage("Reason must not exceed 500 characters.")
            .Must(reason => !reason.Any(char.IsControl))
            .WithMessage("Reason cannot contain control characters.")
            .OverridePropertyName("reason");
        validator.RuleFor(command => command.Version).GreaterThan(0u)
            .WithMessage("Version is required.").OverridePropertyName("version");
    }
}

public sealed class DeactivatePropertyCommandHandler(PropertyLifecycleService service)
    : IRequestHandler<DeactivatePropertyCommand, PropertyDto>
{
    public Task<PropertyDto> Handle(DeactivatePropertyCommand request, CancellationToken cancellationToken) =>
        service.HandleAsync(request, cancellationToken);
}

public sealed class ReactivatePropertyCommandHandler(PropertyLifecycleService service)
    : IRequestHandler<ReactivatePropertyCommand, PropertyDto>
{
    public Task<PropertyDto> Handle(ReactivatePropertyCommand request, CancellationToken cancellationToken) =>
        service.HandleAsync(request, cancellationToken);
}

public sealed class PropertyLifecycleService(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IPropertyDescendantChecker descendantChecker,
    IPropertyVersionReader versionReader,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IAuditService auditService)
{
    public async Task<PropertyDto> HandleAsync(IPropertyLifecycleCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id ?? throw new UnauthorizedAccessException();
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
        var actor = await accessService.GetAccessSnapshotAsync(userId, cancellationToken);
        if (!actor.Capabilities.Contains(Capabilities.PropertyCreate))
        {
            await transaction.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.MissingCapability, cancellationToken);
            throw new ForbiddenAccessException();
        }

        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var property = await context.Properties.SingleOrDefaultAsync(candidate =>
            candidate.Id == request.Id && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)), cancellationToken);
        if (property is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.TargetNotFound, cancellationToken);
            throw new NotFoundException("Property", request.Id.ToString("D"));
        }

        if (!scope.HasGlobalAccess)
        {
            await transaction.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.GlobalPropertyScopeRequired, cancellationToken);
            throw new ForbiddenAccessException();
        }

        if (!request.Activate && await descendantChecker.HasActiveDescendantsAsync(request.Id, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.ActiveDescendants, cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle,
                "A Property with active descendants cannot be deactivated.");
        }

        var transitioned = request.Activate ? property.Reactivate() : property.Deactivate();
        if (!transitioned)
        {
            await transaction.RollbackAsync(cancellationToken);
            await DenyAsync(actor, request, AuditReasonCode.InvalidLifecycleTransition, cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle,
                "The Property is already in the requested lifecycle state.");
        }

        context.SetOriginalPropertyVersion(property, request.Version);
        auditService.StageSucceeded(new AuditEventDraft(actor, request.AuditAction,
            Capabilities.PropertyCreate, request.AuditResourceType, request.Id, request.Id, null,
            [
                new AuditFieldChange("Code", property.Code.Value, property.Code.Value),
                new AuditFieldChange("Reason", null, request.Reason.Trim()),
                new AuditFieldChange("Status", request.Activate ? "inactive" : "active",
                    property.Status.ToCanonicalValue()),
            ]));

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            var current = await versionReader.GetCurrentVersionAsync(request.Id, cancellationToken);
            throw new ConflictException(ConflictKind.Concurrency,
                "The Property changed after it was read. Reload it and retry.",
                current?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception exception) when (databaseExceptionClassifier.IsSerializationFailure(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            var current = await versionReader.GetCurrentVersionAsync(request.Id, cancellationToken);
            throw new ConflictException(ConflictKind.Lifecycle,
                "The Property hierarchy changed concurrently. Reload it and retry.",
                current?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return new PropertyDto(property.Id, property.Code.Value, property.Name, property.Address,
            property.Description, property.Status.ToCanonicalValue(), property.Version);
    }

    private Task DenyAsync(AuditActorSnapshot actor, IPropertyLifecycleCommand request, string reason,
        CancellationToken cancellationToken) => auditService.WriteDeniedAsync(new AuditEventDraft(actor,
            request.AuditAction, Capabilities.PropertyCreate, request.AuditResourceType,
            request.Id, request.Id, null, Array.Empty<AuditFieldChange>(), reason), cancellationToken);
}

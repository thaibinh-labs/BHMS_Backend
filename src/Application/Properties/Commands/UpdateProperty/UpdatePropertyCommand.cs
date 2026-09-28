using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Queries;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

[Authorize(Capabilities.PropertyManage)]
public sealed record UpdatePropertyCommand(
    Guid Id,
    string Name,
    string? Address,
    string? Description,
    uint Version) : IRequest<PropertyDto>, IAuditedRequest
{
    public string AuditAction => Common.Auditing.AuditAction.UpdateProperty;
    public string AuditResourceType => Common.Auditing.AuditResourceType.Property;
    public Guid? AuditResourceId => Id;
    public Guid? AuditPropertyId => Id;
    public string? AuditWorkflowReference => null;
}

public sealed class UpdatePropertyCommandValidator : AbstractValidator<UpdatePropertyCommand>
{
    public UpdatePropertyCommandValidator()
    {
        RuleFor(command => command.Name).Cascade(CascadeMode.Stop).Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage("Name is required.")
            .Must(value => value.Trim().Length <= Property.NameMaxLength)
            .WithMessage($"Name must not exceed {Property.NameMaxLength} characters.")
            .Must(value => !value.Any(char.IsControl))
            .WithMessage("Name cannot contain control characters.").OverridePropertyName("name");
        RuleFor(command => command.Address)
            .Cascade(CascadeMode.Stop)
            .Must(value => value is null || value.Trim().Length <= Property.AddressMaxLength)
            .WithMessage($"Address must not exceed {Property.AddressMaxLength} characters.")
            .Must(value => value is null || !value.Any(char.IsControl))
            .WithMessage("Address cannot contain control characters.").OverridePropertyName("address");
        RuleFor(command => command.Description)
            .Cascade(CascadeMode.Stop)
            .Must(value => value is null || value.Trim().Length <= Property.DescriptionMaxLength)
            .WithMessage($"Description must not exceed {Property.DescriptionMaxLength} characters.")
            .Must(value => value is null || !value.Any(char.IsControl))
            .WithMessage("Description cannot contain control characters.").OverridePropertyName("description");
        RuleFor(command => command.Version).GreaterThan(0u)
            .WithMessage("Version is required.").OverridePropertyName("version");
    }
}

public sealed class UpdatePropertyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IPropertyScopeResolver scopeResolver,
    IPropertyVersionReader versionReader,
    IDatabaseExceptionClassifier databaseExceptionClassifier,
    IAuditService auditService)
    : IRequestHandler<UpdatePropertyCommand, PropertyDto>
{
    public async Task<PropertyDto> Handle(UpdatePropertyCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id ?? throw new UnauthorizedAccessException();
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);
        var actor = await accessService.GetAccessSnapshotAsync(userId, cancellationToken);
        if (!actor.Capabilities.Contains(Capabilities.PropertyManage))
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

        var before = (property.Name, property.Address, property.Description);
        property.UpdateDetails(request.Name, request.Address, request.Description);
        context.SetOriginalPropertyVersion(property, request.Version);
        auditService.StageSucceeded(new AuditEventDraft(actor, request.AuditAction,
            Capabilities.PropertyManage, request.AuditResourceType, request.Id, request.Id, null,
            ChangedFields(before, request)));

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
            throw new ConflictException(ConflictKind.Concurrency,
                "The Property changed concurrently. Reload it and retry.",
                current?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return new PropertyDto(property.Id, property.Code.Value, property.Name, property.Address,
            property.Description, property.Status.ToCanonicalValue(), property.Version);
    }

    private Task DenyAsync(AuditActorSnapshot actor, UpdatePropertyCommand request, string reason,
        CancellationToken cancellationToken) => auditService.WriteDeniedAsync(new AuditEventDraft(actor,
            request.AuditAction, Capabilities.PropertyManage, request.AuditResourceType,
            request.Id, request.Id, null, Array.Empty<AuditFieldChange>(), reason), cancellationToken);

    private static IReadOnlyCollection<AuditFieldChange> ChangedFields(
        (string Name, string? Address, string? Description) beforeValue,
        UpdatePropertyCommand request)
    {
        var changes = new List<AuditFieldChange>();
        Add(nameof(Property.Name), beforeValue.Name, request.Name.Trim());
        Add(nameof(Property.Address), beforeValue.Address, NormalizeOptional(request.Address));
        Add(nameof(Property.Description), beforeValue.Description, NormalizeOptional(request.Description));
        return changes;

        void Add(string field, string? before, string? after)
        {
            if (!string.Equals(before, after, StringComparison.Ordinal))
                changes.Add(new AuditFieldChange(field, before, after));
        }
    }

    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

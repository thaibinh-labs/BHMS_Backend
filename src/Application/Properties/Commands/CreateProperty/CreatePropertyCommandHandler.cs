using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

public sealed class CreatePropertyCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IDatabaseExceptionClassifier databaseExceptionClassifier)
    : IRequestHandler<CreatePropertyCommand, CreatePropertyResult>
{
    public async Task<CreatePropertyResult> Handle(
        CreatePropertyCommand request,
        CancellationToken cancellationToken)
    {
        var actorUserId = currentUser.Id ?? throw new UnauthorizedAccessException();
        await using var transaction = await context.BeginSerializableTransactionAsync(cancellationToken);

        var actor = await accessService.GetAccessSnapshotAsync(actorUserId, cancellationToken);
        var denialReason = !actor.Capabilities.Contains(Capabilities.PropertyCreate)
            ? AuditReasonCode.MissingCapability
            : await accessService.HasGlobalPropertyAccessAsync(actorUserId, cancellationToken)
                ? null
                : AuditReasonCode.GlobalPropertyScopeRequired;

        if (denialReason is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            await auditService.WriteDeniedAsync(new AuditEventDraft(
                actor,
                request.AuditAction,
                Capabilities.PropertyCreate,
                request.AuditResourceType,
                null,
                null,
                request.AuditWorkflowReference,
                Array.Empty<AuditFieldChange>(),
                denialReason), cancellationToken);
            throw new ForbiddenAccessException();
        }

        var property = Property.Create(
            request.Code,
            request.Name,
            request.Address,
            request.Description);

        context.Properties.Add(property);

        auditService.StageSucceeded(new AuditEventDraft(
            actor,
            request.AuditAction,
            Capabilities.PropertyCreate,
            request.AuditResourceType,
            property.Id,
            property.Id,
            request.AuditWorkflowReference,
            [
                new AuditFieldChange("Code", null, property.Code.Value),
                new AuditFieldChange("Status", null, property.Status.ToCanonicalValue()),
            ]));

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (databaseExceptionClassifier.IsUniqueConstraintViolation(
            exception,
            DatabaseConstraintNames.PropertyNormalizedCodeUnique))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConflictException(
                ConflictKind.Duplicate,
                "A Property with the same code already exists.");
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

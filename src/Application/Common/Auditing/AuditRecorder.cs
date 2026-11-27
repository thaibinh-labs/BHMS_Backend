using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Application.Common.Security;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Application.Common.Auditing;

/// <summary>
/// Builds every audit event from the request, its <see cref="AuditedAttribute"/> declaration, the
/// current access and the handler's <see cref="IAuditScope"/>, then validates and writes it.
/// </summary>
public sealed class AuditRecorder(
    AuditCatalog catalog,
    IAuditEventWriter writer,
    ICurrentAccess access,
    AuditScope scope,
    ILogger<AuditRecorder> logger
)
{
    public bool IsAudited(object request) => catalog.Command(request.GetType()) is not null;

    /// <summary>Drops what an earlier request in the same scope left behind.</summary>
    public void Reset() => scope.Clear();

    /// <summary>Stages the success event in the business transaction, unless the handler skipped it.</summary>
    public void Succeeded(object request)
    {
        var command = Command(request);
        try
        {
            if (scope.Skipped)
            {
                return;
            }
            var definition = command.Definition(request);
            var resourceId = scope.ResourceId ?? ResourceOf(command, request);
            writer.StageSucceeded(
                Prepare(
                    new AuditEventDraft(
                        access.AuditActor,
                        definition.Action,
                        command.Capability,
                        definition.ResourceType,
                        resourceId,
                        PropertyOf(definition, resourceId, command.PropertyId(request)),
                        scope.WorkflowReference,
                        scope.Captured(definition, resourceId).Concat(scope.Changes).ToArray(),
                        BusinessReason: definition.AllowsReason ? command.Reason(request) : null,
                        ResourceReference: scope.ReferenceOf(definition, resourceId)
                    ),
                    AuditOutcome.Succeeded
                )
            );
        }
        finally
        {
            scope.Clear();
            scope.Rebase();
        }
    }

    /// <summary>Writes a denial in its own transaction; the request's own changes are gone.</summary>
    public Task Denied(object request, string reasonCode, CancellationToken cancellationToken)
    {
        scope.Clear();
        var command = Command(request);
        var definition = command.Definition(request);
        var resourceId = ResourceOf(command, request);
        return writer.WriteDeniedAsync(
            Prepare(
                new AuditEventDraft(
                    access.AuditActor,
                    definition.Action,
                    command.Capability,
                    definition.ResourceType,
                    resourceId,
                    PropertyOf(definition, resourceId, command.PropertyId(request)),
                    null,
                    [],
                    reasonCode
                ),
                AuditOutcome.Denied
            ),
            cancellationToken
        );
    }

    /// <summary>Stages a success event done by the system itself, outside any request.</summary>
    public void System(
        string action,
        string resourceType,
        Guid resourceId,
        IReadOnlyCollection<AuditFieldChange> changes
    ) =>
        writer.StageSucceeded(
            Prepare(
                new AuditEventDraft(
                    AuditActorSnapshot.System,
                    action,
                    null,
                    resourceType,
                    resourceId,
                    null,
                    null,
                    changes
                ),
                AuditOutcome.Succeeded
            )
        );

    private AuditedCommand Command(object request) =>
        catalog.Command(request.GetType())
        ?? throw new InvalidOperationException(
            $"{request.GetType().Name} is not an audited command."
        );

    private Guid? ResourceOf(AuditedCommand command, object request) =>
        command.ResourceIsActor ? access.UserId : command.ResourceId(request);

    private static Guid? PropertyOf(
        AuditOperationDefinition definition,
        Guid? resourceId,
        Guid? propertyId
    ) => definition.ResourceType == AuditResourceType.Property ? resourceId : propertyId;

    private ValidatedAuditEvent Prepare(AuditEventDraft draft, string outcome)
    {
        try
        {
            return ValidatedAuditEvent.Prepare(draft, outcome, catalog);
        }
        catch (AuditContractViolationException exception)
        {
            // Only the bounded violation category is logged, never submitted metadata or values.
            logger.AuditContractViolation(exception.Kind);
            throw;
        }
    }
}

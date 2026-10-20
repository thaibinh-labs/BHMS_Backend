using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Common.Persistence;

public static class MutationAudit
{
    public static void Capture(
        MutationAttempt attempt,
        AuditOperationDefinition operation,
        AuditActorSnapshot actor,
        Guid? resourceId,
        Guid? propertyId,
        string? workflowReference = null
    ) =>
        attempt.AuditContext = new MutationAuditContext(
            operation,
            actor,
            resourceId,
            propertyId,
            workflowReference
        );

    public static void Capture(
        MutationAttempt attempt,
        IAuditedRequest request,
        AuditActorSnapshot actor,
        Guid? resourceId,
        Guid? propertyId
    ) =>
        Capture(
            attempt,
            request.AuditOperation,
            actor,
            resourceId,
            propertyId,
            request.AuditWorkflowReference
        );

    public static Task<AuditEventDraft?> PrepareDenialAsync(
        MutationAttempt attempt,
        ApplicationError error,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var audit =
            attempt.AuditContext
            ?? throw new InvalidOperationException("Mutation audit context is missing.");
        return Task.FromResult<AuditEventDraft?>(
            AuditEventFactory.Denied(
                audit.Operation,
                audit.Actor,
                audit.ResourceId,
                audit.PropertyId,
                error.DenialReasonCode!,
                audit.WorkflowReference
            )
        );
    }
}

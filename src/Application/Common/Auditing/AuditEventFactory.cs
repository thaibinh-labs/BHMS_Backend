namespace BHMS_Backend.Application.Common.Auditing;

public static class AuditEventFactory
{
    public static AuditEventDraft Succeeded(
        AuditOperationDefinition operation,
        AuditActorSnapshot actor,
        Guid resourceId,
        Guid? propertyId,
        IReadOnlyCollection<AuditFieldChange> changes,
        string? businessReason = null,
        string? resourceReference = null,
        string? workflowReference = null
    ) =>
        new(
            actor,
            operation.Action,
            operation.RequiredCapability,
            operation.ResourceType,
            resourceId,
            propertyId,
            workflowReference,
            changes,
            BusinessReason: businessReason,
            ResourceReference: resourceReference
        );

    public static AuditEventDraft Denied(
        AuditOperationDefinition operation,
        AuditActorSnapshot actor,
        Guid? resourceId,
        Guid? propertyId,
        string reasonCode,
        string? workflowReference = null
    ) =>
        new(
            actor,
            operation.Action,
            operation.RequiredCapability,
            operation.ResourceType,
            resourceId,
            propertyId,
            workflowReference,
            [],
            reasonCode
        );
}

public enum AuditContractViolationKind
{
    UnknownOperation,
    Metadata,
    Fields,
    Value,
}

public sealed class AuditContractViolationException(AuditContractViolationKind kind)
    : InvalidOperationException("The audit event does not match its registered contract.")
{
    public AuditContractViolationKind Kind { get; } = kind;
}

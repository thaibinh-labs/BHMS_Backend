namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditEvent
{
    internal const string AppendOnlyMessage = "AuditEvent records are append-only.";

    private AuditEvent() { }

    internal AuditEvent(
        Guid id,
        DateTimeOffset occurredAtUtc,
        string actorKind,
        Guid? actorId,
        string actorRolesJson,
        string actorCapabilitiesJson,
        string action,
        string? requiredCapability,
        string resourceType,
        Guid? resourceId,
        Guid? propertyId,
        string outcome,
        string? reasonCode,
        string? businessReason,
        string? resourceReference,
        string changesJson,
        string? workflowReference,
        string? traceId
    )
    {
        Id = id;
        OccurredAtUtc = occurredAtUtc;
        ActorKind = actorKind;
        ActorId = actorId;
        ActorRolesJson = actorRolesJson;
        ActorCapabilitiesJson = actorCapabilitiesJson;
        Action = action;
        RequiredCapability = requiredCapability;
        ResourceType = resourceType;
        ResourceId = resourceId;
        PropertyId = propertyId;
        Outcome = outcome;
        ReasonCode = reasonCode;
        BusinessReason = businessReason;
        ResourceReference = resourceReference;
        ChangesJson = changesJson;
        WorkflowReference = workflowReference;
        TraceId = traceId;
    }

    public Guid Id { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public string ActorKind { get; private set; } = string.Empty;
    public Guid? ActorId { get; private set; }
    public string ActorRolesJson { get; private set; } = "[]";
    public string ActorCapabilitiesJson { get; private set; } = "[]";
    public string Action { get; private set; } = string.Empty;
    public string? RequiredCapability { get; private set; }
    public string ResourceType { get; private set; } = string.Empty;
    public Guid? ResourceId { get; private set; }
    public Guid? PropertyId { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public string? ReasonCode { get; private set; }
    public string? BusinessReason { get; private set; }
    public string? ResourceReference { get; private set; }
    public string ChangesJson { get; private set; } = "[]";
    public string? WorkflowReference { get; private set; }
    public string? TraceId { get; private set; }
}

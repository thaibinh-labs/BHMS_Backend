namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditEvent
{
    private AuditEvent() { }

    internal AuditEvent(
        Guid id,
        DateTimeOffset occurredAtUtc,
        string actorKind,
        string? actorId,
        string actorRolesJson,
        string actorCapabilitiesJson,
        string action,
        string? requiredCapability,
        string resourceType,
        string? resourceId,
        string? propertyId,
        string outcome,
        string? reasonCode,
        string changesJson,
        string? workflowReference,
        string? traceId)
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
        ChangesJson = changesJson;
        WorkflowReference = workflowReference;
        TraceId = traceId;
    }

    public Guid Id { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public string ActorKind { get; private set; } = string.Empty;
    public string? ActorId { get; private set; }
    public string ActorRolesJson { get; private set; } = "[]";
    public string ActorCapabilitiesJson { get; private set; } = "[]";
    public string Action { get; private set; } = string.Empty;
    public string? RequiredCapability { get; private set; }
    public string ResourceType { get; private set; } = string.Empty;
    public string? ResourceId { get; private set; }
    public string? PropertyId { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public string? ReasonCode { get; private set; }
    public string ChangesJson { get; private set; } = "[]";
    public string? WorkflowReference { get; private set; }
    public string? TraceId { get; private set; }
}

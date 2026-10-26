namespace BHMS_Backend.Application.Audit;

public sealed record AuditFilters(
    Guid? PropertyId = null,
    Guid? ActorId = null,
    string? ActorKind = null,
    string? Action = null,
    string? ResourceType = null,
    Guid? ResourceId = null,
    string? Outcome = null,
    string? ReasonCode = null,
    string? WorkflowReference = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    int? Limit = null,
    string? Search = null
);

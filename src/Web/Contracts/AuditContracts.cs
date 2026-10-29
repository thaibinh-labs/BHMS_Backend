namespace BHMS_Backend.Web.Contracts;

public sealed record AuditCurrentIdentityResponse(string? Code, string? Name);

public sealed record AuditEventActorResponse(string Kind, Guid? Id, string? CurrentDisplayName);

public sealed record AuditResourceResponse(
    string Type,
    Guid? Id,
    string? Reference,
    AuditCurrentIdentityResponse? Current
);

public sealed record AuditPropertyResponse(Guid Id, AuditCurrentIdentityResponse? Current);

public sealed record AuditSummaryResponse(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    AuditEventActorResponse Actor,
    string Action,
    AuditResourceResponse Resource,
    AuditPropertyResponse? Property,
    string Outcome,
    string? ReasonCode,
    string? WorkflowReference
);

public sealed record AuditChangeResponse(
    string Name,
    string? Before,
    string? After,
    bool IsRedacted
);

public sealed record AuditActorRoleResponse(Guid Id, string Name);

public sealed record AuditReferenceResponse(
    string Type,
    Guid Id,
    Guid? PropertyId,
    AuditCurrentIdentityResponse? Current
);

public sealed record AuditActorAccessSnapshotResponse(
    string Kind,
    Guid? Id,
    IReadOnlyCollection<AuditActorRoleResponse> Roles,
    IReadOnlyCollection<string> Capabilities,
    bool IsRedacted
);

public sealed record AuditDetailResponse(
    AuditSummaryResponse Event,
    string? RequiredCapability,
    AuditActorAccessSnapshotResponse ActorAccessSnapshot,
    IReadOnlyList<AuditChangeResponse> Changes,
    string? BusinessReason,
    bool IsBusinessReasonRedacted,
    string? TraceId
)
{
    public IReadOnlyList<AuditReferenceResponse> References { get; init; } = [];
}

public sealed record AuditActorResponse(Guid Id, string DisplayName, bool IsActive);

public sealed record AuditPageResponse<T>(
    IReadOnlyList<T> Items,
    bool HasMore,
    string? NextCursor,
    DateTimeOffset? EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc
);

public sealed record AuditOptionResponse(string Code, string Label);

public sealed record AuditFilterOptionsResponse(
    IReadOnlyList<AuditOptionResponse> Actions,
    IReadOnlyList<AuditOptionResponse> ResourceTypes,
    IReadOnlyList<AuditOptionResponse> Outcomes,
    IReadOnlyList<AuditOptionResponse> ActorKinds
);

public sealed record SearchAuditEventsRequest(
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
    string? Cursor = null
);

public sealed record SearchAuditActorsRequest(
    Guid? PropertyId = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? Search = null,
    int? Limit = null,
    string? Cursor = null
);

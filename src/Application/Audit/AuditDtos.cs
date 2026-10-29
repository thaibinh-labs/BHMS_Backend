using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Audit;

public sealed record AuditSummaryDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string ActorKind,
    Guid? ActorId,
    string Action,
    string ResourceType,
    Guid? ResourceId,
    Guid? PropertyId,
    string? ResourceReference,
    string Outcome,
    string? ReasonCode,
    string? WorkflowReference,
    string? ActorDisplayName = null,
    AuditCurrentIdentityDto? CurrentProperty = null,
    AuditCurrentIdentityDto? CurrentResource = null
);

public sealed record AuditChangeDto(string Name, string? Before, string? After, bool IsRedacted);

public sealed record AuditReferenceDto(
    string Type,
    Guid Id,
    Guid? PropertyId,
    AuditCurrentIdentityDto? Current
);

public sealed record AuditDetailDto(
    AuditSummaryDto Event,
    string? RequiredCapability,
    AuditActorSnapshot Actor,
    IReadOnlyList<AuditChangeDto> Changes,
    string? BusinessReason,
    bool IsBusinessReasonRedacted,
    string? TraceId,
    bool IsActorAccessRedacted
)
{
    public IReadOnlyList<AuditReferenceDto> References { get; init; } = [];
}

public sealed record AuditActorDto(Guid Id, string DisplayName, bool IsActive);

public sealed record AuditPage<T>(
    IReadOnlyList<T> Items,
    bool HasMore,
    string? NextCursor,
    DateTimeOffset? EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc
);

public sealed record AuditCurrentIdentityDto(string? Code, string? Name);

public sealed record AuditOptionDto(string Code, string Label);

public sealed record AuditFilterOptionsDto(
    IReadOnlyList<AuditOptionDto> Actions,
    IReadOnlyList<AuditOptionDto> ResourceTypes,
    IReadOnlyList<AuditOptionDto> Outcomes,
    IReadOnlyList<AuditOptionDto> ActorKinds
);

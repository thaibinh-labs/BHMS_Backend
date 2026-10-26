using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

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

public sealed record AuditDetailDto(
    AuditSummaryDto Event,
    string? RequiredCapability,
    AuditActorSnapshot Actor,
    IReadOnlyList<AuditChangeDto> Changes,
    string? BusinessReason,
    bool IsBusinessReasonRedacted,
    string? TraceId,
    bool IsActorAccessRedacted
);

public sealed record AuditActorDto(Guid Id, string DisplayName, bool IsActive);

public sealed record AuditPage<T>(
    IReadOnlyList<T> Items,
    bool HasMore,
    string? NextCursor,
    DateTimeOffset? EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc
);

// Internal read documents are deliberately separate from the HTTP detail contract.
public sealed record AuditStoredDetail(
    AuditSummaryDto Event,
    string? RequiredCapability,
    AuditActorSnapshot Actor,
    IReadOnlyList<AuditFieldChange> Changes,
    string? BusinessReason,
    string? TraceId
);

public sealed record AuditCursor(
    int Version,
    string Purpose,
    Guid ReaderId,
    Guid AccessVersion,
    AuditFilters Filters,
    Guid LastId,
    DateTimeOffset? LastOccurredAtUtc = null,
    string? LastDisplayName = null
);

public interface IAuditCursorCodec
{
    string Protect(AuditCursor cursor);

    Result<AuditCursor> Unprotect(string token);
}

public sealed record AuditCurrentIdentityDto(string? Code, string? Name);

public sealed record AuditIdentityKey(string ResourceType, Guid ResourceId, Guid? PropertyId);

public sealed record AuditIdentityBatch(
    IReadOnlySet<Guid> PropertyIds,
    IReadOnlySet<AuditIdentityKey> Targets
);

public sealed record AuditIdentityResult(
    IReadOnlyDictionary<Guid, AuditCurrentIdentityDto> Properties,
    IReadOnlyDictionary<AuditIdentityKey, AuditCurrentIdentityDto> Resources
);

public interface IAuditReadStore
{
    Task<AuditIdentityResult> ReadCurrentIdentitiesAsync(
        AuditIdentityBatch batch,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<AuditSummaryDto>> ReadEventsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken
    );

    Task<AuditStoredDetail?> ReadDetailAsync(
        PropertyScope scope,
        Guid eventId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<AuditActorDto>> ReadActorsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken
    );
}

public sealed record AuditOptionDto(string Code, string Label);

public sealed record AuditFilterOptionsDto(
    IReadOnlyList<AuditOptionDto> Actions,
    IReadOnlyList<AuditOptionDto> ResourceTypes,
    IReadOnlyList<AuditOptionDto> Outcomes,
    IReadOnlyList<AuditOptionDto> ActorKinds
);

using BHMS_Backend.Application.Common.Auditing;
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
    string? Search = null);

public sealed record AuditSummary(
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
    string? WorkflowReference);

public sealed record AuditChange(
    string Name,
    string? Before,
    string? After,
    bool IsRedacted);

public sealed record AuditDetail(
    AuditSummary Event,
    string? RequiredCapability,
    AuditActorSnapshot Actor,
    IReadOnlyList<AuditChange> Changes,
    string? BusinessReason,
    bool IsBusinessReasonRedacted,
    string? TraceId,
    bool IsActorAccessRedacted);

public sealed record AuditActorItem(
    Guid Id,
    string DisplayName,
    bool IsActive);

public sealed record AuditPage<T>(
    IReadOnlyList<T> Items,
    bool HasMore,
    string? NextCursor,
    DateTimeOffset? EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc);

// Internal read documents are deliberately separate from the HTTP detail contract.
public sealed record AuditStoredDetail(
    AuditSummary Event,
    string? RequiredCapability,
    AuditActorSnapshot Actor,
    IReadOnlyList<AuditFieldChange> Changes,
    string? BusinessReason,
    string? TraceId);

public sealed record AuditCursor(
    int Version,
    string Purpose,
    Guid ReaderId,
    Guid AccessVersion,
    AuditFilters Filters,
    Guid LastId,
    DateTimeOffset? LastOccurredAtUtc = null,
    string? LastDisplayName = null);

public interface IAuditCursorCodec
{
    string Protect(AuditCursor cursor);

    AuditCursor Unprotect(string token);
}

public interface IAuditReadStore
{
    Task<IReadOnlyList<AuditSummary>> ReadEventsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken);

    Task<AuditStoredDetail?> ReadDetailAsync(
        PropertyScope scope,
        Guid eventId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditActorItem>> ReadActorsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken);
}

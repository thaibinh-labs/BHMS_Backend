namespace BHMS_Backend.Application.Audit;

public sealed record AuditCursor(
    int Version,
    string Purpose,
    Guid ReaderId,
    AuditFilters Filters,
    Guid LastId,
    DateTimeOffset? LastOccurredAtUtc = null,
    string? LastDisplayName = null
);

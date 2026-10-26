namespace BHMS_Backend.Application.Audit;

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

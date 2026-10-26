using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Audit;

// Unmasked historical evidence: pass through AuditReadProjector before mapping to Web contracts.
public sealed record AuditStoredDetail(
    AuditSummaryDto Event,
    string? RequiredCapability,
    AuditActorSnapshot Actor,
    IReadOnlyList<AuditFieldChange> Changes,
    string? BusinessReason,
    string? TraceId
);

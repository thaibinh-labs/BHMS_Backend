using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IAuditService
{
    void StageSucceeded(AuditEventDraft auditEvent);

    Task WriteDeniedAsync(
        AuditEventDraft auditEvent,
        CancellationToken cancellationToken = default
    );
}

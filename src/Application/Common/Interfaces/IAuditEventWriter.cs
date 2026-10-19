using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IAuditEventWriter
{
    void StageSucceeded(ValidatedAuditEvent auditEvent);

    Task WriteDeniedAsync(
        ValidatedAuditEvent auditEvent,
        CancellationToken cancellationToken = default
    );
}

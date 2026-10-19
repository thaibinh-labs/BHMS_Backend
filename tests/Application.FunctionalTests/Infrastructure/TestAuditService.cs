using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Auditing;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

internal sealed class TestAuditService(ApplicationAuditService audit) : IAuditService
{
    internal IAuditService? Override { get; set; }

    public void StageSucceeded(AuditEventDraft auditEvent)
    {
        (Override ?? audit).StageSucceeded(auditEvent);
    }

    public Task WriteDeniedAsync(
        AuditEventDraft auditEvent,
        CancellationToken cancellationToken = default
    )
    {
        return (Override ?? audit).WriteDeniedAsync(auditEvent, cancellationToken);
    }
}

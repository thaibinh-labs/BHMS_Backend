using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Application.Common.Auditing;

public sealed class ApplicationAuditService(
    AuditContractCatalog catalog,
    IAuditEventWriter writer,
    ILogger<ApplicationAuditService> logger
) : IAuditService
{
    public void StageSucceeded(AuditEventDraft auditEvent) =>
        writer.StageSucceeded(Prepare(auditEvent, AuditOutcome.Succeeded));

    public Task WriteDeniedAsync(
        AuditEventDraft auditEvent,
        CancellationToken cancellationToken = default
    ) => writer.WriteDeniedAsync(Prepare(auditEvent, AuditOutcome.Denied), cancellationToken);

    private ValidatedAuditEvent Prepare(AuditEventDraft draft, string outcome)
    {
        try
        {
            return ValidatedAuditEvent.Prepare(draft, outcome, catalog);
        }
        catch (AuditContractViolationException exception)
        {
            // Only the bounded violation category is logged, never submitted metadata or values.
            logger.AuditContractViolation(exception.Kind);
            throw;
        }
    }
}

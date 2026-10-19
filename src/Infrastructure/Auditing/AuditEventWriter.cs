using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditEventWriter(
    ApplicationDbContext context,
    IDbContextFactory<AuditDbContext> auditContextFactory,
    TimeProvider timeProvider
) : IAuditEventWriter
{
    private static readonly JsonSerializerOptions s_serializerOptions = new(
        JsonSerializerDefaults.Web
    );

    public void StageSucceeded(ValidatedAuditEvent auditEvent)
    {
        RequireOutcome(auditEvent, AuditOutcome.Succeeded);
        context.AuditEvents.Add(CreateEvent(auditEvent));
    }

    public async Task WriteDeniedAsync(
        ValidatedAuditEvent auditEvent,
        CancellationToken cancellationToken = default
    )
    {
        RequireOutcome(auditEvent, AuditOutcome.Denied);
        await using var denialContext = await auditContextFactory.CreateDbContextAsync(
            cancellationToken
        );
        denialContext.AuditEvents.Add(CreateEvent(auditEvent));
        await denialContext.SaveChangesAsync(cancellationToken);
    }

    private AuditEvent CreateEvent(ValidatedAuditEvent auditEvent)
    {
        var draft = auditEvent.Draft;
        var roles = draft
            .Actor.Roles.OrderBy(role => role.Id)
            .ThenBy(role => role.Name, StringComparer.Ordinal)
            .ToArray();
        var capabilities = draft
            .Actor.Capabilities.OrderBy(capability => capability, StringComparer.Ordinal)
            .ToArray();
        var changes = draft
            .Changes.OrderBy(change => change.Name, StringComparer.Ordinal)
            .ToArray();
        var traceId = CorrelationContext.TraceId;

        return new AuditEvent(
            Guid.CreateVersion7(),
            timeProvider.GetUtcNow(),
            draft.Actor.Kind,
            draft.Actor.Id,
            JsonSerializer.Serialize(roles, s_serializerOptions),
            JsonSerializer.Serialize(capabilities, s_serializerOptions),
            draft.Action,
            draft.RequiredCapability,
            draft.ResourceType,
            draft.ResourceId,
            draft.PropertyId,
            auditEvent.Outcome,
            draft.ReasonCode,
            draft.BusinessReason,
            draft.ResourceReference,
            JsonSerializer.Serialize(changes, s_serializerOptions),
            draft.WorkflowReference,
            string.IsNullOrEmpty(traceId) ? null : traceId
        );
    }

    private static void RequireOutcome(ValidatedAuditEvent auditEvent, string outcome)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        if (auditEvent.Outcome != outcome)
        {
            throw new InvalidOperationException("The audit writer received an invalid outcome.");
        }
    }
}

using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ApplicationDbContext _context;
    private readonly IDbContextFactory<AuditDbContext> _auditContextFactory;
    private readonly TimeProvider _timeProvider;

    public AuditService(
        ApplicationDbContext context,
        IDbContextFactory<AuditDbContext> auditContextFactory,
        TimeProvider timeProvider)
    {
        _context = context;
        _auditContextFactory = auditContextFactory;
        _timeProvider = timeProvider;
    }

    public void StageSucceeded(AuditEventDraft auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        if (auditEvent.ReasonCode is not null)
        {
            throw new ArgumentException("A successful audit event cannot contain a reason code.", nameof(auditEvent));
        }

        _context.AuditEvents.Add(CreateEvent(auditEvent, AuditOutcome.Succeeded));
    }

    public async Task WriteDeniedAsync(
        AuditEventDraft auditEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        if (string.IsNullOrWhiteSpace(auditEvent.ReasonCode))
        {
            throw new ArgumentException("A denied audit event requires a stable reason code.", nameof(auditEvent));
        }

        await using var context = await _auditContextFactory.CreateDbContextAsync(cancellationToken);
        context.AuditEvents.Add(CreateEvent(auditEvent, AuditOutcome.Denied));
        await context.SaveChangesAsync(cancellationToken);
    }

    private AuditEvent CreateEvent(AuditEventDraft draft, string outcome)
    {
        ValidateDraft(draft, outcome);

        var roles = draft.Actor.Roles
            .OrderBy(role => role.Id)
            .ThenBy(role => role.Name, StringComparer.Ordinal)
            .ToArray();
        var capabilities = draft.Actor.Capabilities
            .OrderBy(capability => capability, StringComparer.Ordinal)
            .ToArray();
        var changes = draft.Changes
            .OrderBy(change => change.Name, StringComparer.Ordinal)
            .ToArray();
        var traceId = CorrelationContext.TraceId;

        return new AuditEvent(
            Guid.CreateVersion7(),
            _timeProvider.GetUtcNow(),
            draft.Actor.Kind,
            draft.Actor.Id,
            JsonSerializer.Serialize(roles, SerializerOptions),
            JsonSerializer.Serialize(capabilities, SerializerOptions),
            draft.Action,
            draft.RequiredCapability,
            draft.ResourceType,
            draft.ResourceId,
            draft.PropertyId,
            outcome,
            draft.ReasonCode,
            draft.BusinessReason,
            draft.ResourceReference,
            JsonSerializer.Serialize(changes, SerializerOptions),
            draft.WorkflowReference,
            string.IsNullOrEmpty(traceId) ? null : traceId);
    }

    private static void ValidateDraft(AuditEventDraft draft, string outcome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Actor.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Action);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.ResourceType);
        if (string.Equals(draft.Actor.Kind, AuditActorKind.User, StringComparison.Ordinal)
            && draft.Actor.Id is null)
        {
            throw new ArgumentException("A User audit actor requires an actor ID.", nameof(draft));
        }

        if (!string.Equals(outcome, AuditOutcome.Succeeded, StringComparison.Ordinal)
            && draft.BusinessReason is not null)
        {
            throw new ArgumentException(
                "Only a successful audit event can contain a business reason.",
                nameof(draft));
        }

        var isPropertyLifecycle = string.Equals(
                draft.Action,
                AuditAction.DeactivateProperty,
                StringComparison.Ordinal)
            || string.Equals(
                draft.Action,
                AuditAction.ReactivateProperty,
                StringComparison.Ordinal);
        var isBuildingLifecycle = draft.Action is AuditAction.DeactivateBuilding or AuditAction.ReactivateBuilding;
        var isFloorLifecycle = draft.Action is AuditAction.DeactivateFloor or AuditAction.ReactivateFloor;
        if ((isPropertyLifecycle || isBuildingLifecycle || isFloorLifecycle)
            && string.Equals(outcome, AuditOutcome.Succeeded, StringComparison.Ordinal)
            && (string.IsNullOrWhiteSpace(draft.BusinessReason)
                || string.IsNullOrWhiteSpace(draft.ResourceReference)))
        {
            throw new ArgumentException(
                "A successful hierarchy lifecycle audit requires a business reason and resource reference.",
                nameof(draft));
        }
    }
}

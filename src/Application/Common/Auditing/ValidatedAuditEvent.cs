using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

public sealed class ValidatedAuditEvent
{
    private ValidatedAuditEvent(AuditEventDraft draft, string outcome)
    {
        Draft = draft;
        Outcome = outcome;
    }

    public AuditEventDraft Draft { get; }

    public string Outcome { get; }

    internal static ValidatedAuditEvent Prepare(
        AuditEventDraft draft,
        string outcome,
        AuditCatalog catalog
    )
    {
        ArgumentNullException.ThrowIfNull(draft);
        var definition =
            catalog.Find(draft.Action, draft.ResourceType)
            ?? throw new AuditContractViolationException(
                AuditContractViolationKind.UnknownOperation
            );
        var success = outcome == AuditOutcome.Succeeded;

        if (!HasValidMetadata(draft, definition, success))
        {
            throw new AuditContractViolationException(AuditContractViolationKind.Metadata);
        }

        // Freeze a private copy before validation so the writer cannot observe a changed payload.
        var changes = draft.Changes.ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            if (
                !success
                || !names.Add(change.Name)
                || !definition.Fields.TryGetValue(change.Name, out var field)
            )
            {
                throw new AuditContractViolationException(AuditContractViolationKind.Fields);
            }

            if (!field.AcceptsWrite(change.Before) || !field.AcceptsAfterWrite(change.After))
            {
                throw new AuditContractViolationException(AuditContractViolationKind.Value);
            }
        }

        if (success && !definition.VariableFields && names.Count != definition.Fields.Count)
        {
            throw new AuditContractViolationException(AuditContractViolationKind.Fields);
        }

        var actorSnapshot = draft.Actor with
        {
            Roles = Array.AsReadOnly(draft.Actor.Roles.ToArray()),
            Capabilities = Array.AsReadOnly(draft.Actor.Capabilities.ToArray()),
        };

        return new(
            draft with
            {
                Actor = actorSnapshot,
                Changes = Array.AsReadOnly(changes),
            },
            outcome
        );
    }

    private static bool HasValidMetadata(
        AuditEventDraft draft,
        AuditOperationDefinition definition,
        bool success
    )
    {
        var validActor = draft.Actor.Kind switch
        {
            AuditActorKind.User => draft.Actor.Id is { } actorId && actorId != Guid.Empty,
            AuditActorKind.System => draft.Actor.Id is null,
            _ => false,
        };

        if (
            !validActor
            || draft.RequiredCapability is { } capability && !CapabilityCatalog.IsKnown(capability)
            || draft.ResourceId == Guid.Empty
            || draft.PropertyId == Guid.Empty
            || definition.GlobalOnly && draft.PropertyId is not null
            || !Within(draft.WorkflowReference, AuditLimits.WorkflowReferenceMaxLength)
            || !Within(draft.BusinessReason, AuditLimits.BusinessReasonMaxLength)
            || !Within(draft.ResourceReference, AuditLimits.ResourceReferenceMaxLength)
        )
        {
            return false;
        }

        if (!success)
        {
            return !string.IsNullOrWhiteSpace(draft.ReasonCode)
                && Within(draft.ReasonCode, AuditLimits.ReasonCodeMaxLength)
                && draft.BusinessReason is null
                && draft.ResourceReference is null;
        }

        return draft.ResourceId.HasValue
            && draft.ReasonCode is null
            && (!definition.RequiresProperty || draft.PropertyId.HasValue)
            && (!definition.RequiresReason || !string.IsNullOrWhiteSpace(draft.BusinessReason))
            && (definition.AllowsReason || draft.BusinessReason is null)
            && (
                !definition.RequiresReference || !string.IsNullOrWhiteSpace(draft.ResourceReference)
            )
            && (definition.AllowsReference || draft.ResourceReference is null);
    }

    private static bool Within(string? value, int length) =>
        value is null || value.Length <= length;
}

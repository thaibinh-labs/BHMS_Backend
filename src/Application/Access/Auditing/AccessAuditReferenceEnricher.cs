using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access.Auditing;

// Only consume masked detail. Recorded values are never rewritten by reference enrichment.
public sealed class AccessAuditReferenceEnricher(IAuditReadStore store)
{
    public async Task<IReadOnlyList<AuditReferenceDto>> EnrichAsync(
        AuditDetailDto detail,
        AuditReaderSession reader,
        CancellationToken cancellationToken
    )
    {
        var summary = detail.Event;
        if (
            summary.Outcome != AuditOutcome.Succeeded
            || summary.ResourceId is null
            || summary.ResourceId == Guid.Empty
            || summary.PropertyId == Guid.Empty
            || !Allows(reader.Scope, summary.PropertyId)
        )
        {
            return [];
        }

        var references = new HashSet<AuditIdentityKey>();
        foreach (var change in detail.Changes)
        {
            if (change.IsRedacted || !HoldsAssignments(summary, change.Name))
            {
                continue;
            }
            var fieldReferences = new HashSet<AuditIdentityKey>();
            if (
                TryCollect(change.Before, fieldReferences)
                && TryCollect(change.After, fieldReferences)
            )
            {
                references.UnionWith(fieldReferences);
            }
        }
        if (references.Count == 0)
        {
            return [];
        }

        var batch = new AuditIdentityBatch(
            references
                .Where(key => Allows(reader.PropertyNames, key.PropertyId))
                .Select(key => key.ResourceId)
                .ToHashSet(),
            new HashSet<AuditIdentityKey>()
        );
        var identities =
            batch.PropertyIds.Count > 0 || batch.Targets.Count > 0
                ? await store.ReadCurrentIdentitiesAsync(batch, cancellationToken)
                : new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                );

        return references
            .OrderBy(key => key.ResourceType, StringComparer.Ordinal)
            .ThenBy(key => key.PropertyId)
            .ThenBy(key => key.ResourceId)
            .Select(key => new AuditReferenceDto(
                key.ResourceType,
                key.ResourceId,
                key.PropertyId,
                key.ResourceType == AuditResourceType.Property
                    ? batch.PropertyIds.Contains(key.ResourceId)
                        ? identities.Properties.GetValueOrDefault(key.ResourceId)
                        : null
                    : batch.Targets.Contains(key)
                        ? identities.Resources.GetValueOrDefault(key)
                        : null
            ))
            .ToArray();
    }

    private static bool HoldsAssignments(AuditSummaryDto summary, string field) =>
        summary.Action is AuditAction.CreateUser or AuditAction.ReplaceUserAccess
        && summary.ResourceType == AuditResourceType.User
        && field == "Assignments"
        && summary.PropertyId is null;

    // A malformed list yields no reference at all rather than a partial one.
    private static bool TryCollect(string? text, HashSet<AuditIdentityKey> references)
    {
        if (text is null)
        {
            return true;
        }
        var properties = new HashSet<Guid>();
        foreach (var item in text.Length == 0 ? [] : text.Split(';'))
        {
            var parts = item.Split(':');
            if (
                parts.Length != 3
                || !TryId(parts[0], out var property)
                || parts[1].Length == 0
                || !properties.Add(property)
                || !IsCapabilityList(parts[2])
            )
            {
                return false;
            }
            references.Add(new(AuditResourceType.Property, property, property));
        }
        return true;
    }

    private static bool IsCapabilityList(string text) =>
        text.Length == 0
        || text.Split(',')
            .All(key =>
                key.Length > 0
                && key.All(character =>
                    char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'
                )
            );

    private static bool TryId(string text, out Guid id)
    {
        id = Guid.Empty;
        return text.Length == 36 && Guid.TryParseExact(text, "D", out id) && id != Guid.Empty;
    }

    private static bool Allows(PropertyScope scope, Guid? propertyId) =>
        scope.HasGlobalAccess || propertyId is { } id && scope.PropertyIds.Contains(id);
}

using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access.Auditing;

// Only consume masked detail. Recorded values are never rewritten by reference enrichment.
public sealed class AccessAuditReferenceEnricher(IAuditReadStore store, IAccessService access)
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
            var kind = KindFor(summary, change.Name);
            if (change.IsRedacted || kind == ReferenceKind.None)
            {
                continue;
            }
            var fieldReferences = new HashSet<AuditIdentityKey>();
            if (
                TryCollect(kind, change.Before, summary.PropertyId, fieldReferences)
                && TryCollect(kind, change.After, summary.PropertyId, fieldReferences)
            )
            {
                references.UnionWith(fieldReferences);
            }
        }
        if (references.Count == 0)
        {
            return [];
        }

        var empty = new PropertyScope(false, new HashSet<Guid>());
        var propertyScope = references.Any(key => key.ResourceType == AuditResourceType.Property)
            ? await access.GetPropertyScopeAsync(
                reader.ReaderId,
                Capabilities.PropertyRead,
                cancellationToken
            )
            : empty;
        var usersScope = references.Any(key =>
            key.ResourceType is AuditResourceType.Role or AuditResourceType.User
        )
            ? await access.GetPropertyScopeAsync(
                reader.ReaderId,
                Capabilities.AccessUsersManage,
                cancellationToken
            )
            : empty;
        var rolesScope = references.Any(key => key.ResourceType == AuditResourceType.Role)
            ? await access.GetPropertyScopeAsync(
                reader.ReaderId,
                Capabilities.AccessRolesManage,
                cancellationToken
            )
            : empty;
        var batch = new AuditIdentityBatch(
            references
                .Where(key =>
                    key.ResourceType == AuditResourceType.Property
                    && Allows(propertyScope, key.PropertyId)
                )
                .Select(key => key.ResourceId)
                .ToHashSet(),
            references
                .Where(key =>
                    key.ResourceType switch
                    {
                        AuditResourceType.Role => Allows(usersScope, key.PropertyId)
                            || Allows(rolesScope, key.PropertyId),
                        AuditResourceType.User => reader.Scope.HasGlobalAccess
                            && usersScope.HasGlobalAccess,
                        _ => false,
                    }
                )
                .ToHashSet()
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

    private static ReferenceKind KindFor(AuditSummaryDto summary, string field) =>
        (summary.Action, summary.ResourceType, field, summary.PropertyId.HasValue) switch
        {
            (
                AuditAction.CreateUser or AuditAction.ReplaceUserAccess,
                AuditResourceType.User,
                "Assignments",
                false
            ) => ReferenceKind.Assignments,
            (
                AuditAction.ReplacePropertyAccess,
                AuditResourceType.User,
                "RoleId",
                true
            ) => ReferenceKind.Role,
            (
                AuditAction.ResetDevelopmentAccess,
                AuditResourceType.User,
                "DeactivatedStaffIds",
                false
            ) => ReferenceKind.Staff,
            _ => ReferenceKind.None,
        };

    private static bool TryCollect(
        ReferenceKind kind,
        string? text,
        Guid? propertyId,
        HashSet<AuditIdentityKey> references
    )
    {
        if (text is null)
        {
            return true;
        }
        if (kind == ReferenceKind.Assignments)
        {
            var properties = new HashSet<Guid>();
            foreach (var item in text.Length == 0 ? [] : text.Split(';'))
            {
                var parts = item.Split(':');
                if (
                    parts.Length != 3
                    || !TryId(parts[0], out var property)
                    || !TryId(parts[1], out var role)
                    || !properties.Add(property)
                    || !IsCapabilityList(parts[2])
                )
                {
                    return false;
                }
                references.Add(new(AuditResourceType.Property, property, property));
                references.Add(new(AuditResourceType.Role, role, property));
            }
            return true;
        }
        if (kind == ReferenceKind.Role)
        {
            if (!TryId(text, out var role))
            {
                return false;
            }
            references.Add(new(AuditResourceType.Role, role, propertyId));
            return true;
        }
        foreach (var item in text.Length == 0 ? [] : text.Split(','))
        {
            if (!TryId(item, out var user))
            {
                return false;
            }
            references.Add(new(AuditResourceType.User, user, null));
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

    private enum ReferenceKind
    {
        None,
        Assignments,
        Role,
        Staff,
    }
}

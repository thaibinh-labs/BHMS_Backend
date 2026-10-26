using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public sealed class AuditIdentityEnricher(
    IAuditReadStore store,
    IAccessService access,
    AuditContractCatalog catalog
)
{
    public async Task<AuditSummaryDto[]> EnrichAsync(
        IReadOnlyList<AuditSummaryDto> events,
        AuditReaderSession reader,
        CancellationToken cancellationToken
    )
    {
        if (events.Count == 0)
        {
            return [];
        }

        var candidates = events.Where(IsEligibleTarget).ToArray();
        var empty = new PropertyScope(false, new HashSet<Guid>());
        var propertyScope = events.Any(value => value.PropertyId.HasValue)
            ? await access.GetPropertyScopeAsync(
                reader.ReaderId,
                Capabilities.PropertyRead,
                cancellationToken
            )
            : empty;
        var usersScope = candidates.Any(value =>
            value.ResourceType is AuditResourceType.User or AuditResourceType.Role
        )
            ? await access.GetPropertyScopeAsync(
                reader.ReaderId,
                Capabilities.AccessUsersManage,
                cancellationToken
            )
            : empty;
        var rolesScope = candidates.Any(value => value.ResourceType == AuditResourceType.Role)
            ? await access.GetPropertyScopeAsync(
                reader.ReaderId,
                Capabilities.AccessRolesManage,
                cancellationToken
            )
            : empty;

        var properties = events
            .Where(value => value.PropertyId is { } id && Allows(propertyScope, id))
            .Select(value => value.PropertyId!.Value)
            .ToHashSet();
        var targets = candidates
            .Where(value =>
                value.ResourceType switch
                {
                    AuditResourceType.User => Allows(usersScope, value.PropertyId),
                    AuditResourceType.Role => value.PropertyId.HasValue
                        ? Allows(usersScope, value.PropertyId)
                            || Allows(rolesScope, value.PropertyId)
                        : rolesScope.HasGlobalAccess,
                    _ => value.PropertyId is { } id
                        && Allows(propertyScope, id)
                        && (
                            value.ResourceType != AuditResourceType.Property
                            || value.ResourceId == id
                        ),
                }
            )
            .Select(value => new AuditIdentityKey(
                value.ResourceType,
                value.ResourceId!.Value,
                value.PropertyId
            ))
            .ToHashSet();
        var identities =
            properties.Count == 0 && targets.Count == 0
                ? new AuditIdentityResult(
                    new Dictionary<Guid, AuditCurrentIdentityDto>(),
                    new Dictionary<AuditIdentityKey, AuditCurrentIdentityDto>()
                )
                : await store.ReadCurrentIdentitiesAsync(
                    new(properties, targets),
                    cancellationToken
                );

        return events
            .Select(value =>
                value with
                {
                    CurrentProperty = value.PropertyId is { } id
                        ? identities.Properties.GetValueOrDefault(id)
                        : null,
                    // A denied/unknown event can share a target key with an eligible event.
                    CurrentResource =
                        IsEligibleTarget(value) && value.ResourceId is { } resourceId
                            ? identities.Resources.GetValueOrDefault(
                                new(value.ResourceType, resourceId, value.PropertyId)
                            )
                            : null,
                }
            )
            .ToArray();
    }

    private bool IsEligibleTarget(AuditSummaryDto value)
    {
        if (
            value.Outcome != AuditOutcome.Succeeded
            || value.ResourceId is null
            || value.ResourceId == Guid.Empty
            || value.PropertyId == Guid.Empty
            || value.ResourceType
                is not (
                    AuditResourceType.Property
                    or AuditResourceType.Building
                    or AuditResourceType.Floor
                    or AuditResourceType.Room
                    or AuditResourceType.User
                    or AuditResourceType.Role
                )
        )
        {
            return false;
        }
        var definition = catalog.Find(value.Action, value.ResourceType);
        return definition is not null
            && (!definition.GlobalOnly || value.PropertyId is null)
            && (!definition.RequiresProperty || value.PropertyId.HasValue);
    }

    private static bool Allows(PropertyScope scope, Guid? propertyId) =>
        scope.HasGlobalAccess || propertyId is { } id && scope.PropertyIds.Contains(id);
}

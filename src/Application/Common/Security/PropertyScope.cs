namespace BHMS_Backend.Application.Common.Security;

/// <summary>
/// The Properties a capability reaches, and the reader's role at each one of them. A global scope
/// reaches every Property and lists none.
/// </summary>
public sealed record PropertyScope(bool HasGlobalAccess, IReadOnlySet<Guid> PropertyIds)
{
    public IReadOnlyDictionary<Guid, string> Roles { get; init; } = new Dictionary<Guid, string>();

    /// <summary>What the role at a scoped Property grants there; nothing outside the scope.</summary>
    public IReadOnlyCollection<string> CapabilitiesAt(Guid propertyId) =>
        Roles.GetValueOrDefault(propertyId) is { } role
        && CapabilityCatalog.DefaultRoleMappings.TryGetValue(role, out var keys)
            ? keys.Where(CapabilityCatalog.IsPropertyEligible).ToArray()
            : [];
}

public interface IPropertyScopeResolver
{
    Task<PropertyScope> ResolveAsync(Guid userId, CancellationToken cancellationToken = default);
}

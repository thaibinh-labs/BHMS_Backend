namespace BHMS_Backend.Application.Common.Security;

public sealed record PropertyScope(
    bool HasGlobalAccess,
    IReadOnlySet<Guid> PropertyIds);

public interface IPropertyScopeResolver
{
    Task<PropertyScope> ResolveAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

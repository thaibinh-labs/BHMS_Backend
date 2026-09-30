using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class PropertyScopeResolver(IAccessService accessService) : IPropertyScopeResolver
{
    public Task<PropertyScope> ResolveAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        accessService.GetPropertyScopeAsync(
            userId,
            Capabilities.PropertyRead,
            cancellationToken);
}

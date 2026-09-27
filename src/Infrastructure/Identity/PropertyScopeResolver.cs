using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class PropertyScopeResolver(ApplicationDbContext context) : IPropertyScopeResolver
{
    public async Task<PropertyScope> ResolveAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await context.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId && candidate.IsActive)
            .Select(candidate => candidate.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (user == Guid.Empty)
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        var isGlobal = await (
            from assignment in context.UserRoles
            join role in context.Roles on assignment.RoleId equals role.Id
            where assignment.UserId == userId && assignment.IsActive && role.IsActive
                && role.IsDefault && role.IsProtected && role.Name == Roles.Owner
            select role.Id).AnyAsync(cancellationToken);
        if (isGlobal)
        {
            return new PropertyScope(true, new HashSet<Guid>());
        }

        var propertyIds = await context.UserPropertyScopes.AsNoTracking()
            .Where(scope => scope.UserId == userId && scope.IsActive)
            .Select(scope => scope.PropertyId)
            .ToHashSetAsync(cancellationToken);
        return new PropertyScope(false, propertyIds);
    }
}

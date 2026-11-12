using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

internal static class AccessTestSupport
{
    /// <summary>
    /// Updates a role through the same port method as <c>PUT /properties/{p}/roles/{r}</c>, so
    /// tests exercise the route's visibility rules. The role's Property comes from storage.
    /// </summary>
    public static async Task<Result<RoleAccessDto>> UpdateRoleAsync(
        this IAccessService service,
        Guid actorId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var propertyId = await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Roles.Where(role => role.Id == roleId)
            .Select(role => role.PropertyId)
            .SingleOrDefaultAsync();
        return await service.UpdateScopedRoleAsync(
            actorId,
            propertyId,
            roleId,
            version,
            capabilities,
            isActive
        );
    }

    /// <summary>The global capabilities of a user, as the authorization pipeline reads them.</summary>
    public static async Task<IReadOnlyCollection<string>> GetCapabilitiesAsync(
        this IAccessService service,
        Guid userId
    ) => (await service.GetAccessSnapshotAsync(userId)).Capabilities;

    // Explicit fixture adaptation only: production never derives property roles from legacy assignments.
    public static async Task<Result> AssignTestPropertyScopesAsync(
        this IAccessService service,
        Guid actorId,
        Guid userId,
        IReadOnlyCollection<Guid> properties
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roles = await (
            from assignment in context.UserRoles
            join role in context.Roles on assignment.RoleId equals role.Id
            where assignment.UserId == userId
            select role
        ).ToArrayAsync();
        var roleId =
            roles
                .FirstOrDefault(role =>
                    role.Name == Roles.Manager || role.Name == Roles.CashierAccountant
                )
                ?.Id
            ?? await context
                .Roles.Where(role => role.Name == Roles.Manager)
                .Select(role => role.Id)
                .SingleAsync();
        var target = await context.Users.AsNoTracking().SingleAsync(user => user.Id == userId);
        var result = await service.SetUserAccessAsync(
            actorId,
            userId,
            target.AccessVersion,
            roles.Any(role => role.Name == Roles.Owner),
            properties.Select(id => new PropertyAccessAssignment(id, roleId, [])).ToArray()
        );
        return result.IsFailure ? Result.Failure(result.Error) : Result.Success();
    }
}

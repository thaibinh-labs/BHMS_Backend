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

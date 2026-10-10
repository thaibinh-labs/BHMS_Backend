using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public async Task InitializeUserAccessAsync(Guid actorId, Guid userId, bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments, CancellationToken cancellationToken = default)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Account onboarding requires an existing transaction.");
        }

        var actor = await RequireManagementAsync(actorId, null, Capabilities.AccessUsersManage, cancellationToken);

        Validate(
            actorId != userId,
            "userId",
            "Account onboarding cannot target the actor.");

        Validate(
            !await context.UserRoles.AnyAsync(row => row.UserId == userId, cancellationToken)
                && !await context.UserPropertyScopes.AnyAsync(row => row.UserId == userId, cancellationToken),
            "access",
            "Account onboarding requires an account without existing assignments.");

        Validate(
            assignments.Count == assignments.Select(item => item.PropertyId).Distinct().Count(),
            "access.assignments",
            "Property assignments must be unique.");

        Validate(
            isOwner ? assignments.Count == 0 : assignments.Count > 0,
            "access.assignments",
            "Owner has global scope; staff require readable Property assignments.");

        if (isOwner)
        {
            var role = await context.Roles.SingleAsync(row => row.IsDefault && row.IsProtected
                && row.PropertyId == null && row.Name == Roles.Owner, cancellationToken);

            await LockRoleAsync(role.Id, false, cancellationToken);

            context.UserRoles.Add(new ApplicationUserRole { UserId = userId, RoleId = role.Id, IsActive = true });
        }
        else
        {
            foreach (var assignment in assignments.OrderBy(item => item.PropertyId))
            {
                await ApplyAssignmentAsync(actorId, userId, assignment, actor, cancellationToken);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}

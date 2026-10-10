using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public async Task ResetDevelopmentAccessAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (!environment.IsDevelopment())
        {
            throw new ForbiddenAccessException();
        }
        await ChangeAsync(
            actorId,
            null,
            "access.development.reset",
            Capabilities.AccessUsersManage,
            AuditResourceType.User,
            actorId,
            async actor =>
            {
                var owners = await OwnerUsers()
                    .Select(user => user.Id)
                    .Distinct()
                    .ToArrayAsync(cancellationToken);
                Validate(owners.Length > 0, "owners", "Development reset requires an active protected Owner.");
                var protectedOwners = await ProtectedOwnerResolver.Assignments(context)
                    .Select(assignment => assignment.UserId)
                    .Distinct()
                    .ToArrayAsync(cancellationToken);
                var users = await context.Users.ToListAsync(cancellationToken);
                await LockUsersAsync(users.Select(user => user.Id), true, cancellationToken);
                var protectedRoleIds = await ProtectedOwnerResolver.Assignments(context)
                    .Select(assignment => assignment.RoleId)
                    .Distinct()
                    .ToArrayAsync(cancellationToken);
                var assignments = await context.UserRoles.ToListAsync(cancellationToken);
                foreach (var assignment in assignments)
                {
                    if (!protectedRoleIds.Contains(assignment.RoleId))
                    {
                        assignment.IsActive = false;
                    }
                }
                var memberships = await context.UserPropertyScopes.ToListAsync(cancellationToken);
                foreach (var membership in memberships)
                {
                    membership.SetActive(false, actorId, timeProvider.GetUtcNow());
                }
                var grants = await context.UserPropertyGrants.ToListAsync(cancellationToken);
                foreach (var grant in grants)
                {
                    grant.IsActive = false;
                    grant.LastModifiedAtUtc = timeProvider.GetUtcNow();
                    grant.LastModifiedByUserId = actorId;
                }
                var legacyRoles = await context.Roles
                    .Where(role => !role.IsDefault && role.PropertyId == null)
                    .ToListAsync(cancellationToken);
                foreach (var role in legacyRoles)
                {
                    role.IsActive = false;
                    role.AccessVersion = Guid.NewGuid();
                }
                foreach (var user in users)
                {
                    if (!protectedOwners.Contains(user.Id))
                    {
                        user.IsActive = false;
                    }
                    await InvalidateAsync(user.Id, actorId, cancellationToken);
                }
                var deactivatedStaffIds = users
                    .Where(user => !protectedOwners.Contains(user.Id))
                    .Select(user => user.Id)
                    .Order()
                    .Select(id => id.ToString("D"));
                Stage(
                    actor,
                    "access.development.reset",
                    Capabilities.AccessUsersManage,
                    AuditResourceType.User,
                    actorId,
                    null,
                    new AuditFieldChange(
                        "DeactivatedStaffIds",
                        null,
                        string.Join(',', deactivatedStaffIds)));
                return true;
            }, cancellationToken);
    }
}

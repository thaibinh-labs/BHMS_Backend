using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public async Task<Result> ResetDevelopmentAccessAsync(
        Guid actorId,
        CancellationToken cancellationToken = default
    )
    {
        if (!environment.IsDevelopment())
        {
            return Result.Failure(AccessErrors.Forbidden());
        }

        return await ChangeAsync(
            actorId,
            null,
            AccessAuditDefinitions.For(AuditAction.ResetDevelopmentAccess),
            actorId,
            async actor =>
            {
                var owners = await OwnerUsers()
                    .Select(user => user.Id)
                    .Distinct()
                    .ToArrayAsync(cancellationToken);
                if (owners.Length == 0)
                {
                    return Result.Failure(
                        ApplicationErrors.Validation(
                            AccessFields.Owners,
                            AccessMessages.ResetOwnerRequired,
                            AuditReasonCode.InvalidAssignment
                        )
                    );
                }
                var protectedOwners = await ProtectedOwnerResolver
                    .Assignments(context)
                    .Select(assignment => assignment.UserId)
                    .Distinct()
                    .ToArrayAsync(cancellationToken);
                var users = await context.Users.ToListAsync(cancellationToken);
                await context.LockAsync<ApplicationUser>(
                    users.Select(user => user.Id),
                    true,
                    cancellationToken
                );
                var protectedRoleIds = await ProtectedOwnerResolver
                    .Assignments(context)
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

                var legacyRoles = await context
                    .Roles.Where(role => !role.IsDefault && role.PropertyId == null)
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
                    .Order();
                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.ResetDevelopmentAccess),
                    actorId,
                    null,
                    AccessAuditEvents.Reset(deactivatedStaffIds)
                );

                return Result.Success();
            },
            cancellationToken
        );
    }
}

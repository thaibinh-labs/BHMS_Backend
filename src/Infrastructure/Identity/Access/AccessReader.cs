using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

/// <summary>Reads a user's authority from the Identity and membership tables.</summary>
public sealed class AccessReader(ApplicationDbContext context) : IAccessReader
{
    public Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => OwnerUsers().AnyAsync(user => user.Id == userId, cancellationToken);

    private IQueryable<ApplicationUser> OwnerUsers() => ProtectedOwnerResolver.ActiveUsers(context);

    internal IQueryable<string> RoleCapabilities(Guid roleId) =>
        from mapping in context.RolePermissions
        join permission in context.PermissionDefinitions
            on mapping.PermissionKey equals permission.Key
        where
            mapping.RoleId == roleId
            && mapping.IsActive
            && permission.IsActive
            && !permission.IsDeprecated
        select permission.Key;

    public async Task<bool> HasCapabilityAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default
    ) =>
        CapabilityCatalog.IsKnown(capability)
        && (await GetAccessSnapshotAsync(userId, cancellationToken)).Capabilities.Contains(
            capability
        );

    public async Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        await context.LockAsync<ApplicationUser>([userId], false, cancellationToken);

        if (!await HasGlobalPropertyAccessAsync(userId, cancellationToken))
        {
            return new AuditActorSnapshot(AuditActorKind.User, userId, [], []);
        }

        var role = await context
            .Roles.AsNoTracking()
            .SingleAsync(
                candidate =>
                    candidate.IsDefault
                    && candidate.IsProtected
                    && candidate.Name == Roles.Owner
                    && candidate.PropertyId == null,
                cancellationToken
            );
        await context.LockAsync<ApplicationRole>([role.Id], false, cancellationToken);
        var capabilities = (await RoleCapabilities(role.Id).ToArrayAsync(cancellationToken))
            .Where(CapabilityCatalog.IsKnown)
            .Order(StringComparer.Ordinal)
            .ToArray();

        return new AuditActorSnapshot(
            AuditActorKind.User,
            userId,
            [new AuditActorRole(role.Id, role.Name!)],
            capabilities
        );
    }

    public Task<Guid> GetAccessVersionAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) =>
        context
            .Users.Where(user => user.Id == userId)
            .Select(user => user.AccessVersion)
            .SingleAsync(cancellationToken);

    public Task<Result<PropertyAccess>> GetPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken = default
    ) => ReadPropertyAccessAsync(userId, propertyId, true, cancellationToken);

    internal async Task<Result<PropertyAccess>> ReadPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        bool requireActive,
        CancellationToken cancellationToken
    )
    {
        await context.LockAsync<ApplicationUser>([userId], false, cancellationToken);
        var user = await context
            .Users.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);

        // The caller's own account missing or inactive is a lost session (401). A missing target
        // account is just a missing resource (404); a 401 here would sign the administrator out.
        if (requireActive && user is not { IsActive: true })
        {
            return Result<PropertyAccess>.Failure(ApplicationErrors.Unauthenticated());
        }

        if (user is null)
        {
            return Result<PropertyAccess>.Failure(
                ApplicationErrors.NotFound(ResourceNames.User, userId)
            );
        }

        if (await HasGlobalPropertyAccessAsync(userId, cancellationToken))
        {
            if (
                !await context.Properties.AnyAsync(
                    property => property.Id == propertyId,
                    cancellationToken
                )
            )
            {
                return Result<PropertyAccess>.Failure(
                    AccessErrors.NotFound(ResourceNames.Property, propertyId)
                );
            }

            var actor = await GetAccessSnapshotAsync(userId, cancellationToken);
            var role = actor.Roles.Single();

            return Result<PropertyAccess>.Success(
                new PropertyAccess(
                    propertyId,
                    role.Id,
                    role.Name,
                    actor.Capabilities,
                    [],
                    actor.Capabilities,
                    user.AccessVersion,
                    true
                )
            );
        }

        var assignment = await context
            .UserPropertyScopes.AsNoTracking()
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.UserId == userId
                    && candidate.PropertyId == propertyId
                    && candidate.IsActive,
                cancellationToken
            );

        if (assignment is null)
        {
            return Result<PropertyAccess>.Failure(
                AccessErrors.NotFound(ResourceNames.Property, propertyId)
            );
        }

        var roleId = assignment.RoleId;
        await context.LockAsync<ApplicationRole>([roleId], false, cancellationToken);
        var assignedRole = await context
            .Roles.AsNoTracking()
            .SingleOrDefaultAsync(role => role.Id == roleId, cancellationToken);

        if (assignedRole is null || !MembershipEligibility.IsAssignable(assignedRole, propertyId))
        {
            return Result<PropertyAccess>.Failure(
                AccessErrors.NotFound(ResourceNames.Property, propertyId)
            );
        }

        var baseline = (await RoleCapabilities(roleId).ToArrayAsync(cancellationToken))
            .Where(CapabilityCatalog.IsPropertyEligible)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var grants = (
            await (
                from grant in context.UserPropertyGrants
                join permission in context.PermissionDefinitions
                    on grant.CapabilityKey equals permission.Key
                where
                    grant.UserId == userId
                    && grant.PropertyId == propertyId
                    && grant.IsActive
                    && permission.IsActive
                    && !permission.IsDeprecated
                select grant.CapabilityKey
            ).ToArrayAsync(cancellationToken)
        )
            .Where(CapabilityCatalog.IsPropertyEligible)
            .Order(StringComparer.Ordinal)
            .ToArray();

        return Result<PropertyAccess>.Success(
            new PropertyAccess(
                propertyId,
                roleId,
                assignedRole.DisplayName ?? assignedRole.Name,
                baseline,
                grants,
                baseline
                    .Union(grants, StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray(),
                user.AccessVersion,
                false
            )
        );
    }

    public async Task<PropertyScope> GetPropertyScopeAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default
    )
    {
        if (!CapabilityCatalog.IsKnown(capability))
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        await context.LockAsync<ApplicationUser>([userId], false, cancellationToken);

        if (
            !await context.Users.AnyAsync(
                user => user.Id == userId && user.IsActive,
                cancellationToken
            )
        )
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        if (await HasGlobalPropertyAccessAsync(userId, cancellationToken))
        {
            return new PropertyScope(
                await HasCapabilityAsync(userId, capability, cancellationToken),
                new HashSet<Guid>()
            );
        }

        if (!CapabilityCatalog.IsPropertyEligible(capability))
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        var allowed = ReadableMembershipPropertyIds(userId, capability);

        return new PropertyScope(false, await allowed.ToHashSetAsync(cancellationToken));
    }

    public Task<bool> HasProtectedOwnerAssignmentAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        return ProtectedOwnerResolver
            .Assignments(context)
            .AnyAsync(assignment => assignment.UserId == userId, cancellationToken);
    }

    public Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken = default)
    {
        return ProtectedOwnerResolver
            .ActiveUsers(context)
            .Select(user => user.Id)
            .Distinct()
            .CountAsync(cancellationToken);
    }

    public Task<bool> HasReadableMembershipAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        // Reactivation needs membership facts independently of the account's inactive status.
        return ReadableMembershipPropertyIds(userId, Capabilities.PropertyRead)
            .AnyAsync(cancellationToken);
    }

    private IQueryable<Guid> ReadableMembershipPropertyIds(Guid userId, string capability)
    {
        var candidates = (
            from scope in context.UserPropertyScopes
            join role in context.Roles on scope.RoleId equals role.Id
            where scope.UserId == userId && scope.IsActive
            select new MembershipEligibility.RoleAtProperty
            {
                Role = role,
                PropertyId = scope.PropertyId,
            }
        )
            .Where(MembershipEligibility.Assignable)
            .Select(candidate => new { candidate.PropertyId, RoleId = candidate.Role.Id });
        var allowed =
            from candidate in candidates
            where
                (
                    from mapping in context.RolePermissions
                    join permission in context.PermissionDefinitions
                        on mapping.PermissionKey equals permission.Key
                    where
                        mapping.RoleId == candidate.RoleId
                        && mapping.IsActive
                        && permission.IsActive
                        && !permission.IsDeprecated
                        && permission.Key == capability
                    select mapping.RoleId
                ).Any()
                || (
                    from grant in context.UserPropertyGrants
                    join permission in context.PermissionDefinitions
                        on grant.CapabilityKey equals permission.Key
                    where
                        grant.UserId == userId
                        && grant.PropertyId == candidate.PropertyId
                        && grant.IsActive
                        && permission.IsActive
                        && !permission.IsDeprecated
                        && permission.Key == capability
                    select grant.UserId
                ).Any()
            select candidate.PropertyId;

        return allowed;
    }
}

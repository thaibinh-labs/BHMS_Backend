using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

/// <summary>The Identity and membership rows behind access administration; no decisions here.</summary>
public sealed class AccessStore(
    ApplicationDbContext context,
    AccessReader reader,
    RoleManager<ApplicationRole> roleManager,
    UserManager<ApplicationUser> userManager,
    TimeProvider timeProvider
) : IAccessStore
{
    public Task LockUsersAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken) =>
        context.LockAsync<ApplicationUser>(userIds, true, cancellationToken);

    public Task LockRolesAsync(
        IEnumerable<Guid> roleIds,
        bool write,
        CancellationToken cancellationToken
    ) => context.LockAsync<ApplicationRole>(roleIds, write, cancellationToken);

    public void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Access changes require an existing transaction.");
        }
    }

    public async Task<AccessUserState?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        await context.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken)
            is { } user
            ? new AccessUserState(user.Id, user.IsActive, user.AccessVersion)
            : null;

    public async Task<UserAccessDto?> GetUserAccessAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var version = await context
            .Users.Where(user => user.Id == userId)
            .Select(user => (Guid?)user.AccessVersion)
            .SingleOrDefaultAsync(cancellationToken);
        if (version is null)
        {
            return null;
        }
        var scopes = await context
            .UserPropertyScopes.AsNoTracking()
            .Where(scope => scope.UserId == userId && scope.IsActive)
            .ToListAsync(cancellationToken);
        var grants = await context
            .UserPropertyGrants.AsNoTracking()
            .Where(grant => grant.UserId == userId && grant.IsActive)
            .ToListAsync(cancellationToken);
        var isGlobalOwner = await ProtectedOwnerResolver
            .Assignments(context)
            .AnyAsync(assignment => assignment.UserId == userId, cancellationToken);
        var assignments = scopes
            .OrderBy(scope => scope.PropertyId)
            .Select(scope => new PropertyAccessAssignment(
                scope.PropertyId,
                scope.RoleId,
                grants
                    .Where(grant => grant.PropertyId == scope.PropertyId)
                    .Select(grant => grant.CapabilityKey)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            ))
            .ToArray();

        return new UserAccessDto(userId, version.Value, isGlobalOwner, assignments);
    }

    public Task<Result<PropertyAccess>> GetMemberAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    ) => reader.ReadPropertyAccessAsync(userId, propertyId, false, cancellationToken);

    public async Task<bool> HasAnyAccessAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.UserRoles.AnyAsync(row => row.UserId == userId, cancellationToken)
        || await context.UserPropertyScopes.AnyAsync(
            row => row.UserId == userId,
            cancellationToken
        );

    // Tracked, so a membership changed earlier in the same change reads as changed.
    public async Task<MembershipState?> GetMembershipAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    ) =>
        await context.UserPropertyScopes.SingleOrDefaultAsync(
            scope => scope.UserId == userId && scope.PropertyId == propertyId,
            cancellationToken
        )
            is { } scope
            ? ToState(scope)
            : null;

    public async Task<IReadOnlyList<MembershipState>> GetActiveMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        (
            await context
                .UserPropertyScopes.Where(scope => scope.UserId == userId && scope.IsActive)
                .ToListAsync(cancellationToken)
        )
            .Select(ToState)
            .ToArray();

    public async Task<IReadOnlyList<MembershipState>> GetActiveRoleMembershipsAsync(
        Guid roleId,
        CancellationToken cancellationToken
    ) =>
        (
            await context
                .UserPropertyScopes.Where(scope => scope.RoleId == roleId && scope.IsActive)
                .ToListAsync(cancellationToken)
        )
            .Select(ToState)
            .ToArray();

    public async Task<IReadOnlyList<Guid>> GetActiveGlobalRoleUsersAsync(
        Guid roleId,
        CancellationToken cancellationToken
    ) =>
        await context
            .UserRoles.Where(assignment => assignment.RoleId == roleId && assignment.IsActive)
            .Select(assignment => assignment.UserId)
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyCollection<string>> GetActiveGrantsAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    ) =>
        await context
            .UserPropertyGrants.Where(grant =>
                grant.UserId == userId && grant.PropertyId == propertyId && grant.IsActive
            )
            .Select(grant => grant.CapabilityKey)
            .ToArrayAsync(cancellationToken);

    public async Task<PropertyStatus?> GetPropertyStatusAsync(
        Guid propertyId,
        CancellationToken cancellationToken
    ) =>
        await context
            .Properties.AsNoTracking()
            .Where(property => property.Id == propertyId)
            .Select(property => (PropertyStatus?)property.Status)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<AccessRoleState?> GetRoleAsync(
        Guid roleId,
        Guid? assignableAt,
        CancellationToken cancellationToken
    ) =>
        await context.Roles.SingleOrDefaultAsync(role => role.Id == roleId, cancellationToken)
            is { } role
            ? new AccessRoleState(
                role.Id,
                role.DisplayName ?? role.Name!,
                role.PropertyId,
                role.IsDefault,
                role.IsProtected,
                role.IsActive,
                role.AccessVersion,
                assignableAt is { } propertyId
                    && MembershipEligibility.IsAssignable(role, propertyId)
            )
            : null;

    public async Task<IReadOnlyCollection<string>> GetRoleCapabilitiesAsync(
        Guid roleId,
        CancellationToken cancellationToken
    ) => await reader.RoleCapabilities(roleId).ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyCollection<RoleAccessDto>> ListRolesAsync(
        Guid? propertyId,
        CancellationToken cancellationToken
    )
    {
        var query = context
            .Roles.AsNoTracking()
            .Where(role =>
                role.IsDefault && role.PropertyId == null
                || propertyId != null && role.PropertyId == propertyId
            );
        if (propertyId is not null)
        {
            query = query.Where(role => !role.IsProtected);
        }

        var rows = await query.OrderBy(role => role.Name).ToListAsync(cancellationToken);
        var ids = rows.Select(role => role.Id).ToArray();
        var mappings = await (
            from mapping in context.RolePermissions
            join permission in context.PermissionDefinitions
                on mapping.PermissionKey equals permission.Key
            where
                ids.Contains(mapping.RoleId)
                && mapping.IsActive
                && permission.IsActive
                && !permission.IsDeprecated
            select new { mapping.RoleId, permission.Key }
        ).ToListAsync(cancellationToken);

        return rows.Select(role => new RoleAccessDto(
                role.Id,
                role.DisplayName ?? role.Name!,
                role.PropertyId,
                role.IsActive,
                role.IsProtected,
                role.AccessVersion,
                mappings
                    .Where(mapping =>
                        mapping.RoleId == role.Id && CapabilityCatalog.IsKnown(mapping.Key)
                    )
                    .Select(mapping => mapping.Key)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            ))
            .ToArray();
    }

    public Task<Result<PagedResult<AccessUserSummaryDto>>> ListUsersAsync(
        Guid? propertyId,
        string? search,
        PageRequest page,
        CancellationToken cancellationToken
    )
    {
        var query = context.Users.AsNoTracking();
        if (propertyId is { } id)
        {
            query = query.Where(user =>
                context.UserPropertyScopes.Any(scope =>
                    scope.UserId == user.Id && scope.PropertyId == id && scope.IsActive
                )
            );
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = search.Trim().ToUpperInvariant();
            query = query.Where(user =>
                user.NormalizedUserName != null && user.NormalizedUserName.Contains(normalized)
                || user.DisplayName != null && user.DisplayName.ToUpper().Contains(normalized)
            );
        }

        return query
            .OrderBy(user => user.NormalizedUserName)
            .ThenBy(user => user.Id)
            .ToPagedResultAsync(
                page,
                user => new AccessUserSummaryDto(
                    user.Id,
                    // ApplicationUserNames.Shown, inlined because EF translates this constructor.
                    user.DisplayName
                        ?? user.UserName
                        ?? user.Email
                        ?? user.Id.ToString(),
                    user.IsActive,
                    ProtectedOwnerResolver
                        .Assignments(context)
                        .Any(assignment => assignment.UserId == user.Id)
                ),
                cancellationToken
            );
    }

    public async Task UpsertMembershipAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        Guid roleId,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var existing = await context.UserPropertyScopes.SingleOrDefaultAsync(
            scope => scope.UserId == userId && scope.PropertyId == propertyId,
            cancellationToken
        );
        if (existing is null)
        {
            context.UserPropertyScopes.Add(
                new UserPropertyScope(userId, propertyId, roleId, actorId, now)
            );
        }
        else
        {
            existing.SetRole(roleId, actorId, now);
        }
    }

    public async Task EndMembershipAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    )
    {
        var membership = await context.UserPropertyScopes.SingleAsync(
            scope => scope.UserId == userId && scope.PropertyId == propertyId,
            cancellationToken
        );
        membership.SetActive(false, actorId, timeProvider.GetUtcNow());
        await ReplaceGrantsAsync(actorId, userId, propertyId, [], cancellationToken);
    }

    public async Task ReplaceGrantsAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .UserPropertyGrants.Where(grant =>
                grant.UserId == userId && grant.PropertyId == propertyId
            )
            .ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        foreach (var row in rows)
        {
            row.IsActive = grants.Contains(row.CapabilityKey);
            row.LastModifiedAtUtc = now;
            row.LastModifiedByUserId = actorId;
        }
        foreach (var key in grants.Where(key => rows.All(row => row.CapabilityKey != key)))
        {
            context.UserPropertyGrants.Add(
                new UserPropertyGrant
                {
                    UserId = userId,
                    PropertyId = propertyId,
                    CapabilityKey = key,
                    IsActive = true,
                    CreatedAtUtc = now,
                    CreatedByUserId = actorId,
                    LastModifiedAtUtc = now,
                    LastModifiedByUserId = actorId,
                }
            );
        }
    }

    public async Task SetGlobalOwnerAsync(
        Guid userId,
        bool isOwner,
        CancellationToken cancellationToken
    )
    {
        var ownerRole = await context.Roles.SingleAsync(
            role =>
                role.IsDefault
                && role.IsProtected
                && role.PropertyId == null
                && role.Name == Roles.Owner,
            cancellationToken
        );
        if (isOwner)
        {
            await context.LockAsync<ApplicationRole>([ownerRole.Id], false, cancellationToken);
        }
        var assignments = await context
            .UserRoles.Where(assignment => assignment.UserId == userId)
            .ToListAsync(cancellationToken);
        foreach (var assignment in assignments)
        {
            assignment.IsActive = isOwner && assignment.RoleId == ownerRole.Id;
        }
        if (isOwner && assignments.All(assignment => assignment.RoleId != ownerRole.Id))
        {
            context.UserRoles.Add(
                new ApplicationUserRole
                {
                    UserId = userId,
                    RoleId = ownerRole.Id,
                    IsActive = true,
                }
            );
        }
    }

    public async Task<Result<Guid>> CreateRoleAsync(
        Guid roleId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken
    )
    {
        var role = new ApplicationRole
        {
            Id = roleId,
            Name = $"{propertyId:N}:{name}",
            DisplayName = name,
            PropertyId = propertyId,
            IsActive = true,
            IsDefault = false,
            IsProtected = false,
        };
        var outcome = RoleOutcomeTranslator.Translate(await roleManager.CreateAsync(role));
        if (outcome.IsFailure)
        {
            return Result<Guid>.Failure(outcome.Error);
        }
        context.RolePermissions.AddRange(
            capabilities.Select(key => new RolePermission
            {
                RoleId = role.Id,
                PermissionKey = key,
                IsActive = true,
            })
        );
        return Result<Guid>.Success(role.AccessVersion);
    }

    public async Task<Guid> UpdateRoleAsync(
        Guid roleId,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken
    )
    {
        var role = await context.Roles.SingleAsync(
            candidate => candidate.Id == roleId,
            cancellationToken
        );
        var mappings = await context
            .RolePermissions.Where(mapping => mapping.RoleId == roleId)
            .ToListAsync(cancellationToken);
        foreach (var mapping in mappings)
        {
            mapping.IsActive = capabilities.Contains(mapping.PermissionKey);
        }
        context.RolePermissions.AddRange(
            capabilities
                .Where(key => mappings.All(mapping => mapping.PermissionKey != key))
                .Select(key => new RolePermission
                {
                    RoleId = roleId,
                    PermissionKey = key,
                    IsActive = true,
                })
        );
        role.IsActive = isActive;
        role.AccessVersion = Guid.NewGuid();
        return role.AccessVersion;
    }

    public async Task InvalidateAsync(
        Guid userId,
        Guid actorId,
        CancellationToken cancellationToken
    )
    {
        var user = await context.Users.SingleAsync(
            candidate => candidate.Id == userId,
            cancellationToken
        );
        user.AccessVersion = Guid.NewGuid();
        user.LastModifiedAtUtc = timeProvider.GetUtcNow();
        user.LastModifiedByUserId = actorId;
        var result = await userManager.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Access invalidation failed.");
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        context.SaveChangesAsync(cancellationToken);

    private static MembershipState ToState(UserPropertyScope scope) =>
        new(scope.UserId, scope.PropertyId, scope.RoleId, scope.IsActive);
}

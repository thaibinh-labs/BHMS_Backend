using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public async Task<UserAccessDocument> GetUserAccessAsync(
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await RequireManagementAsync(
            actorId,
            null,
            Capabilities.AccessUsersManage,
            cancellationToken);

        return await ReadUserAccessAsync(userId, cancellationToken);
    }

    private async Task<UserAccessDocument> ReadUserAccessAsync(Guid userId, CancellationToken cancellationToken)
    {
        var version = await context.Users.Where(user => user.Id == userId)
            .Select(user => (Guid?)user.AccessVersion).SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("User", userId.ToString("D"));
        var scopes = await context.UserPropertyScopes.AsNoTracking()
            .Where(scope => scope.UserId == userId && scope.IsActive)
            .ToListAsync(cancellationToken);
        var grants = await context.UserPropertyGrants.AsNoTracking()
            .Where(grant => grant.UserId == userId && grant.IsActive).ToListAsync(cancellationToken);
        var isGlobalOwner = await ProtectedOwnerResolver.Assignments(context)
            .AnyAsync(assignment => assignment.UserId == userId, cancellationToken);
        var assignments = scopes
            .OrderBy(scope => scope.PropertyId)
            .Select(scope => new PropertyAccessAssignment(
                scope.PropertyId,
                scope.RoleId,
                grants.Where(grant => grant.PropertyId == scope.PropertyId)
                    .Select(grant => grant.CapabilityKey)
                    .Order(StringComparer.Ordinal)
                    .ToArray()))
            .ToArray();

        return new UserAccessDocument(
            userId,
            version,
            isGlobalOwner,
            assignments);
    }

    public async Task<PropertyAccess> GetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await RequireManagementAsync(
            actorId,
            propertyId,
            Capabilities.AccessUsersManage,
            cancellationToken);

        return await ReadPropertyAccessAsync(
            userId,
            propertyId,
            false,
            cancellationToken);
    }

    public Task<UserAccessDocument> SetUserAccessAsync(
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(
            actorId,
            null,
            AccessAuditDefinitions.For(AuditAction.ReplaceUserAccess),
            userId,
            async actor =>
            {
                if (actorId == userId)
                {
                    throw new ForbiddenAccessException();
                }

                await LockUsersAsync([actorId, userId], true, cancellationToken);

                var target = await GetTargetAsync(userId, version, cancellationToken);

                Validate(
                    assignments.Count == assignments.Select(item => item.PropertyId).Distinct().Count(),
                    "assignments",
                    "Property assignments must be unique.");
                Validate(
                    !isOwner || assignments.Count == 0,
                    "assignments",
                    "Owner has global scope and cannot have operational assignments.");

                var currentAccess = await ReadUserAccessAsync(userId, cancellationToken);
                var before = new UserAccessAuditSnapshot(currentAccess.IsGlobalOwner, currentAccess.Assignments);

                if (target.IsActive && before.IsGlobalOwner && !isOwner
                    && await OwnerUsers().Select(user => user.Id).Distinct().CountAsync(cancellationToken) <= 1)
                {
                    Validate(false, "isGlobalOwner", LastActiveOwnerError);
                }

                var memberships = await context.UserPropertyScopes
                    .Where(scope => scope.UserId == userId && scope.IsActive)
                    .ToListAsync(cancellationToken);
                var removedMemberships = memberships.Where(scope =>
                    assignments.All(item => item.PropertyId != scope.PropertyId));

                foreach (var membership in removedMemberships)
                {
                    membership.SetActive(false, actorId, timeProvider.GetUtcNow());
                    await ReplaceGrantsAsync(
                        actorId,
                        userId,
                        membership.PropertyId,
                        [],
                        cancellationToken);
                }

                foreach (var assignment in assignments)
                {
                    await ApplyAssignmentAsync(
                        actorId,
                        userId,
                        assignment,
                        actor,
                        cancellationToken);
                }

                var ownerRole = await context.Roles.SingleAsync(
                    role => role.IsDefault && role.IsProtected && role.Name == Roles.Owner,
                    cancellationToken);
                var globalAssignments = await context.UserRoles
                    .Where(assignment => assignment.UserId == userId)
                    .ToListAsync(cancellationToken);

                foreach (var assignment in globalAssignments)
                {
                    assignment.IsActive = isOwner && assignment.RoleId == ownerRole.Id;
                }

                if (isOwner && globalAssignments.All(assignment => assignment.RoleId != ownerRole.Id))
                {
                    context.UserRoles.Add(new ApplicationUserRole
                    {
                        UserId = userId,
                        RoleId = ownerRole.Id,
                        IsActive = true
                    });
                }

                if (target.IsActive && !isOwner)
                {
                    Validate(
                        assignments.Count > 0,
                        "assignments",
                        "An active staff account must retain a valid readable assignment.");
                }

                await InvalidateAsync(userId, actorId, cancellationToken);
                await context.SaveChangesAsync(cancellationToken);

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.ReplaceUserAccess),
                    userId,
                    null,
                    AccessAuditEvents.UserAccess(
                        before,
                        new UserAccessAuditSnapshot(isOwner, assignments)));

                return await ReadUserAccessAsync(userId, cancellationToken);
            },
            cancellationToken);

    public Task<PropertyAccess> SetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        Guid version,
        Guid? roleId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(
            actorId,
            propertyId,
            AccessAuditDefinitions.For(AuditAction.ReplacePropertyAccess),
            userId,
            async actor =>
            {
                if (actorId == userId)
                {
                    throw new ForbiddenAccessException();
                }

                await LockUsersAsync([actorId, userId], true, cancellationToken);

                var target = await GetTargetAsync(userId, version, cancellationToken);
                var existing = await context.UserPropertyScopes.SingleOrDefaultAsync(
                    scope =>
                        scope.UserId == userId && scope.PropertyId == propertyId,
                    cancellationToken);
                var isOwner = await HasGlobalPropertyAccessAsync(actorId, cancellationToken);

                if (!isOwner && existing is not { IsActive: true })
                {
                    throw new NotFoundException("User", userId.ToString("D"));
                }

                var targetIsOwner = await ProtectedOwnerResolver.Assignments(context)
                    .AnyAsync(assignment => assignment.UserId == userId, cancellationToken);

                if (targetIsOwner)
                {
                    throw new ForbiddenAccessException();
                }

                var previousGrants = await context.UserPropertyGrants
                    .Where(grant => grant.UserId == userId
                        && grant.PropertyId == propertyId && grant.IsActive)
                    .Select(grant => grant.CapabilityKey)
                    .ToArrayAsync(cancellationToken);
                var before = new MemberAccessAuditSnapshot(existing?.RoleId, previousGrants);

                if (roleId is { } id)
                {
                    await ApplyAssignmentAsync(
                        actorId,
                        userId,
                        new PropertyAccessAssignment(propertyId, id, grants),
                        actor,
                        cancellationToken);
                }
                else
                {
                    Validate(
                        grants.Count == 0,
                        "extraCapabilities",
                        "Removed memberships cannot retain active grants.");

                    if (existing is null)
                    {
                        throw new NotFoundException("User", userId.ToString("D"));
                    }

                    existing.SetActive(false, actorId, timeProvider.GetUtcNow());
                    await ReplaceGrantsAsync(
                        actorId,
                        userId,
                        propertyId,
                        [],
                        cancellationToken);
                }

                await context.SaveChangesAsync(cancellationToken);

                if (target.IsActive)
                {
                    var readable = await GetPropertyScopeAsync(userId, Capabilities.PropertyRead, cancellationToken);
                    Validate(
                        readable.PropertyIds.Count > 0,
                        "assignments",
                        "An active staff account must retain a valid readable assignment.");
                }

                await InvalidateAsync(userId, actorId, cancellationToken);

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.ReplacePropertyAccess),
                    userId,
                    propertyId,
                    AccessAuditEvents.MemberAccess(
                        before,
                        new MemberAccessAuditSnapshot(roleId, grants)));

                if (roleId is null)
                {
                    return new PropertyAccess(
                        propertyId,
                        null,
                        null,
                        [],
                        [],
                        [],
                        target.AccessVersion,
                        false);
                }

                return await ReadPropertyAccessAsync(
                    userId,
                    propertyId,
                    false,
                    cancellationToken);
            },
            cancellationToken);

    private async Task<ApplicationUser> GetTargetAsync(
        Guid userId,
        Guid version,
        CancellationToken cancellationToken)
    {
        var target = await context.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId.ToString("D"));

        if (version != target.AccessVersion)
        {
            throw new ConflictException(ConflictKind.Concurrency, "The User access changed. Reload and retry.");
        }

        return target;
    }

    private async Task ApplyAssignmentAsync(
        Guid actorId,
        Guid userId,
        PropertyAccessAssignment assignment,
        AuditActorSnapshot actor,
        CancellationToken cancellationToken)
    {
        var existing = await context.UserPropertyScopes.SingleOrDefaultAsync(
            scope => scope.UserId == userId
                && scope.PropertyId == assignment.PropertyId,
            cancellationToken);
        var property = await context.Properties.AsNoTracking()
            .SingleOrDefaultAsync(property => property.Id == assignment.PropertyId, cancellationToken)
            ?? throw new NotFoundException("Property", assignment.PropertyId.ToString("D"));

        Validate(
            existing is { IsActive: true } || property.Status == PropertyStatus.Active,
            "propertyId",
            "A newly assigned Property must be active.");

        await LockRoleAsync(assignment.RoleId, false, cancellationToken);

        var role = await context.Roles.SingleOrDefaultAsync(role => role.Id == assignment.RoleId, cancellationToken)
            ?? throw new NotFoundException("Role", assignment.RoleId.ToString("D"));
        Validate(
            CanAssign(role, assignment.PropertyId),
            "roleId",
            "Role must be active and assignable within this Property.");
        Validate(
            assignment.ExtraCapabilities.Count
                == assignment.ExtraCapabilities.Distinct(StringComparer.Ordinal).Count(),
            "extraCapabilities",
            "Grants must be unique.");
        Validate(
            assignment.ExtraCapabilities.All(CapabilityCatalog.IsPropertyEligible),
            "extraCapabilities",
            "Every grant must be a known property-eligible capability.");

        var roleCapabilities = await RoleCapabilities(role.Id).ToArrayAsync(cancellationToken);
        Validate(
            roleCapabilities.All(CapabilityCatalog.IsPropertyEligible),
            "roleId",
            "Operational roles cannot contain Owner-only capabilities.");

        var effective = roleCapabilities
            .Union(assignment.ExtraCapabilities, StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        Validate(
            effective.Contains(Capabilities.PropertyRead),
            "roleId",
            "Each active membership requires property.read.");

        if (!await HasGlobalPropertyAccessAsync(actorId, cancellationToken)
            && effective.Any(capability => !actor.Capabilities.Contains(capability)))
        {
            throw new ForbiddenAccessException();
        }

        var now = timeProvider.GetUtcNow();

        if (existing is null)
        {
            existing = new UserPropertyScope(
                userId,
                assignment.PropertyId,
                role.Id,
                actorId,
                now);
            context.UserPropertyScopes.Add(existing);
        }

        else
        {
            existing.SetRole(role.Id, actorId, now);
        }

        await ReplaceGrantsAsync(
            actorId,
            userId,
            assignment.PropertyId,
            assignment.ExtraCapabilities,
            cancellationToken);
    }

    private async Task ReplaceGrantsAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken)
    {
        var rows = await context.UserPropertyGrants
            .Where(grant => grant.UserId == userId && grant.PropertyId == propertyId)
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
            context.UserPropertyGrants.Add(new UserPropertyGrant
            {
                UserId = userId,
                PropertyId = propertyId,
                CapabilityKey = key,
                IsActive = true,
                CreatedAtUtc = now,
                CreatedByUserId = actorId,
                LastModifiedAtUtc = now,
                LastModifiedByUserId = actorId
            });
        }
    }
}

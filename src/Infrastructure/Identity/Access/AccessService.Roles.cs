using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public Task<RoleAccessDocument> CreatePropertyRoleAsync(
        Guid actorId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(
            actorId,
            propertyId,
            AccessAuditDefinitions.For(AuditAction.CreateRole),
            null,
            async actor =>
            {
                if (!await context.Properties.AnyAsync(property => property.Id == propertyId, cancellationToken))
                {
                    throw new NotFoundException("Property", propertyId.ToString("D"));
                }

                Validate(
                    !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 128,
                    "name",
                    "Role name must contain 1 to 128 characters.");
                ValidateCapabilities(capabilities, actor, propertyEligible: true);

                var role = new ApplicationRole
                {
                    Name = $"{propertyId:N}:{name.Trim()}",
                    DisplayName = name.Trim(),
                    PropertyId = propertyId,
                    IsActive = true,
                    IsDefault = false,
                    IsProtected = false
                };
                var result = await roleManager.CreateAsync(role);

                Validate(
                    result.Succeeded,
                    "name",
                    "The role name is already used in this Property or is invalid.");

                context.RolePermissions.AddRange(capabilities.Select(key => new RolePermission
                {
                    RoleId = role.Id,
                    PermissionKey = key,
                    IsActive = true
                }));

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.CreateRole),
                    role.Id,
                    propertyId,
                    AccessAuditEvents.RoleCreated(capabilities));

                return new RoleAccessDocument(
                    role.Id,
                    role.DisplayName!,
                    propertyId,
                    true,
                    false,
                    role.AccessVersion,
                    capabilities.Order(StringComparer.Ordinal).ToArray());
            },
            cancellationToken);

    public async Task<RoleAccessDocument> UpdateRoleAsync(
        Guid actorId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var propertyId = await context.Roles.Where(role => role.Id == roleId)
            .Select(role => new { role.PropertyId }).SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Role", roleId.ToString("D"));

        return await ChangeAsync(
            actorId,
            propertyId.PropertyId,
            AccessAuditDefinitions.For(AuditAction.SetRoleCapabilities),
            roleId,
            async actor =>
            {
                var assignedUsers = await context.UserPropertyScopes
                    .Where(scope => scope.RoleId == roleId && scope.IsActive)
                    .Select(scope => scope.UserId)
                    .ToArrayAsync(cancellationToken);

                var globalUsers = await context.UserRoles
                    .Where(assignment => assignment.RoleId == roleId && assignment.IsActive)
                    .Select(assignment => assignment.UserId)
                    .ToArrayAsync(cancellationToken);

                await LockUsersAsync(assignedUsers.Concat(globalUsers).Append(actorId), true, cancellationToken);
                await LockRoleAsync(roleId, true, cancellationToken);

                var role = await context.Roles.SingleAsync(candidate => candidate.Id == roleId, cancellationToken);

                if (role.AccessVersion != version)
                {
                    throw new ConflictException(ConflictKind.Concurrency, "The role changed. Reload and retry.");
                }

                if (role.PropertyId is null && !role.IsDefault)
                {
                    throw new ForbiddenAccessException();
                }

                ValidateCapabilities(capabilities, actor, propertyEligible: !role.IsProtected);

                if (role.IsProtected)
                {
                    Validate(
                        isActive
                            && CapabilityCatalog.CriticalOwnerKeys.IsSubsetOf(
                                capabilities.ToHashSet(StringComparer.Ordinal)),
                        "capabilities",
                        "The protected Owner must remain active and retain critical administration capabilities.");
                }

                var before = new RoleAuditSnapshot(
                    await RoleCapabilities(roleId).ToArrayAsync(cancellationToken),
                    role.IsActive);
                var actorHasGlobalAccess = await HasGlobalPropertyAccessAsync(actorId, cancellationToken);

                if (!actorHasGlobalAccess && assignedUsers.Contains(actorId))
                {
                    var own = await GetPropertyAccessAsync(actorId, role.PropertyId!.Value, cancellationToken);
                    var next = capabilities
                        .Union(own.ExtraCapabilities, StringComparer.Ordinal)
                        .ToHashSet(StringComparer.Ordinal);

                    if (!isActive || !next.SetEquals(own.EffectiveCapabilities))
                    {
                        throw new ForbiddenAccessException();
                    }
                }

                var mappings = await context.RolePermissions
                    .Where(mapping => mapping.RoleId == roleId)
                    .ToListAsync(cancellationToken);

                foreach (var mapping in mappings)
                {
                    mapping.IsActive = capabilities.Contains(mapping.PermissionKey);
                }

                var newMappings = capabilities
                    .Where(key => mappings.All(mapping => mapping.PermissionKey != key))
                    .Select(key => new RolePermission
                    {
                        RoleId = roleId,
                        PermissionKey = key,
                        IsActive = true
                    });

                context.RolePermissions.AddRange(newMappings);

                role.IsActive = isActive;
                role.AccessVersion = Guid.NewGuid();

                if (!isActive)
                {
                    var memberships = await context.UserPropertyScopes
                        .Where(scope => scope.RoleId == roleId && scope.IsActive)
                        .ToListAsync(cancellationToken);

                    foreach (var membership in memberships)
                    {
                        membership.SetActive(false, actorId, timeProvider.GetUtcNow());
                        await ReplaceGrantsAsync(
                            actorId,
                            membership.UserId,
                            membership.PropertyId,
                            [],
                            cancellationToken);
                    }
                }

                await context.SaveChangesAsync(cancellationToken);

                foreach (var userId in assignedUsers.Concat(globalUsers).Distinct())
                {
                    if (await context.Users.AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken)
                        && !await HasGlobalPropertyAccessAsync(userId, cancellationToken))
                    {
                        var scope = await GetPropertyScopeAsync(userId, Capabilities.PropertyRead, cancellationToken);
                        Validate(
                            scope.PropertyIds.Count > 0,
                            "capabilities",
                            "Role change would leave an active staff account without readable access.");
                    }

                    await InvalidateAsync(userId, actorId, cancellationToken);
                }

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.SetRoleCapabilities),
                    roleId,
                    role.PropertyId,
                    AccessAuditEvents.RoleChanged(
                        before,
                        new RoleAuditSnapshot(capabilities, role.IsActive)));

                return new RoleAccessDocument(
                    role.Id,
                    role.DisplayName ?? role.Name!,
                    role.PropertyId,
                    role.IsActive,
                    role.IsProtected,
                    role.AccessVersion,
                    capabilities.Order(StringComparer.Ordinal).ToArray());
            },
            cancellationToken);
    }

    private static void ValidateCapabilities(
        IReadOnlyCollection<string> capabilities,
        AuditActorSnapshot actor,
        bool propertyEligible)
    {
        Validate(
            capabilities.Count == capabilities.Distinct(StringComparer.Ordinal).Count(),
            "capabilities",
            "Capabilities must be unique.");
        Validate(
            capabilities.All(CapabilityCatalog.IsKnown),
            "capabilities",
            UnknownCapabilityError);
        Validate(
            !propertyEligible || capabilities.All(CapabilityCatalog.IsPropertyEligible),
            "capabilities",
            "Operational roles cannot contain Owner-only capabilities.");

        var actorCanGrantAllCapabilities = capabilities.All(actor.Capabilities.Contains);

        if (!actorCanGrantAllCapabilities)
        {
            throw new ForbiddenAccessException();
        }
    }

    public async Task<IReadOnlyCollection<RoleAccessDocument>> GetRolesAsync(
        Guid actorId,
        Guid? propertyId,
        CancellationToken cancellationToken = default)
    {
        if (propertyId is { } id)
        {
            var actor = await GetPropertyAccessAsync(actorId, id, cancellationToken);

            if (!actor.EffectiveCapabilities.Contains(Capabilities.AccessRolesManage)
                && !actor.EffectiveCapabilities.Contains(Capabilities.AccessUsersManage))
            {
                throw new ForbiddenAccessException();
            }
        }
        else
        {
            await RequireManagementAsync(
                actorId,
                null,
                Capabilities.AccessRolesManage,
                cancellationToken);
        }

        var query = context.Roles.AsNoTracking().Where(role =>
            role.IsDefault && role.PropertyId == null
                || propertyId != null && role.PropertyId == propertyId);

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
            where ids.Contains(mapping.RoleId)
            && mapping.IsActive
            && permission.IsActive
            && !permission.IsDeprecated
            select new { mapping.RoleId, permission.Key })
            .ToListAsync(cancellationToken);

        var roleDocuments = rows.Select(role => new RoleAccessDocument(
            role.Id,
            role.DisplayName ?? role.Name!,
            role.PropertyId,
            role.IsActive,
            role.IsProtected,
            role.AccessVersion,
            mappings.Where(mapping => mapping.RoleId == role.Id
                && CapabilityCatalog.IsKnown(mapping.Key))
                .Select(mapping => mapping.Key)
                .Order(StringComparer.Ordinal)
                .ToArray()));

        return roleDocuments.ToArray();
    }

    public async Task<PagedResult<AccessUserItem>> GetUsersAsync(
        Guid actorId,
        Guid? propertyId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        await RequireManagementAsync(
            actorId,
            propertyId,
            Capabilities.AccessUsersManage,
            cancellationToken);

        var pagination = new PageRequest(page, pageSize);
        var pagingValidation = await new PageRequestValidator<PageRequest>().ValidateAsync(pagination, cancellationToken);
        if (!pagingValidation.IsValid)
        {
            throw new ValidationException(pagingValidation.Errors.Select(failure => new ValidationFailure(
                failure.PropertyName == nameof(PageRequest.PageSize) ? "pageSize" : "page",
                failure.ErrorMessage)));
        }
        Validate(
            search is null || search.Length <= 100,
            "search",
            "Search is limited to 100 characters.");

        var query = context.Users.AsNoTracking();

        if (propertyId is { } id)
        {
            query = query.Where(user => context.UserPropertyScopes.Any(scope =>
                scope.UserId == user.Id
                    && scope.PropertyId == id
                    && scope.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = search.Trim().ToUpperInvariant();
            query = query.Where(user => user.NormalizedUserName != null
                && user.NormalizedUserName.Contains(normalized)
                || user.DisplayName != null && user.DisplayName.ToUpper().Contains(normalized));
        }

        return await query
            .OrderBy(user => user.NormalizedUserName)
            .ThenBy(user => user.Id)
            .ToPagedResultAsync(pagination, user => new AccessUserItem(
                user.Id,
                user.DisplayName ?? user.UserName ?? user.Email ?? user.Id.ToString(),
                user.IsActive,
                ProtectedOwnerResolver.Assignments(context)
                    .Any(assignment => assignment.UserId == user.Id)), cancellationToken);
    }
}

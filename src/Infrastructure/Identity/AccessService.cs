using System.Data;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class AccessService : IAccessService
{
    public const string LastActiveOwnerError = "At least one active User must retain the protected Owner role.";
    public const string UnknownCapabilityError = "Every capability must exist in the code-owned catalog.";
    public const string GrantBeyondActorError = "The actor cannot grant capabilities outside their effective access.";

    private readonly ApplicationDbContext _context;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuditService _auditService;
    private readonly IPropertyScopeResolver _propertyScopeResolver;

    public AccessService(
        ApplicationDbContext context,
        RoleManager<ApplicationRole> roleManager,
        UserManager<ApplicationUser> userManager,
        IAuditService auditService,
        IPropertyScopeResolver propertyScopeResolver)
    {
        _context = context;
        _roleManager = roleManager;
        _userManager = userManager;
        _auditService = auditService;
        _propertyScopeResolver = propertyScopeResolver;
    }

    public async Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var capabilities = await ActiveCapabilitiesQuery(userId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return capabilities
            .Where(CapabilityCatalog.IsKnown)
            .ToHashSet(StringComparer.Ordinal);
    }

    public Task<bool> HasCapabilityAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default)
    {
        if (!CapabilityCatalog.IsKnown(capability))
        {
            return Task.FromResult(false);
        }

        return ActiveCapabilitiesQuery(userId)
            .AnyAsync(key => key == capability, cancellationToken);
    }

    public async Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var rows = await (
            from userRole in _context.UserRoles
            join role in _context.Roles on userRole.RoleId equals role.Id
            join rolePermission in _context.RolePermissions
                on role.Id equals rolePermission.RoleId into rolePermissions
            from rolePermission in rolePermissions.DefaultIfEmpty()
            join permission in _context.PermissionDefinitions
                on rolePermission.PermissionKey equals permission.Key into permissions
            from permission in permissions.DefaultIfEmpty()
            where userRole.UserId == userId
                && userRole.IsActive
                && role.IsActive
            select new
            {
                RoleId = role.Id,
                RoleName = role.Name ?? string.Empty,
                Capability = rolePermission != null
                    && rolePermission.IsActive
                    && permission != null
                    && permission.IsActive
                    && !permission.IsDeprecated
                        ? permission.Key
                        : null,
            })
            .ToListAsync(cancellationToken);
        var roles = rows
            .Select(row => new AuditActorRole(row.RoleId, row.RoleName))
            .Distinct()
            .OrderBy(role => role.Id)
            .ToArray();
        var capabilities = rows
            .Select(row => row.Capability)
            .Where(capability => capability is not null && CapabilityCatalog.IsKnown(capability))
            .Select(capability => capability!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(capability => capability, StringComparer.Ordinal)
            .ToArray();

        return new AuditActorSnapshot(
            AuditActorKind.User,
            userId,
            roles,
            capabilities);
    }

    public Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return (
            from user in _context.Users
            join userRole in _context.UserRoles on user.Id equals userRole.UserId
            join role in _context.Roles on userRole.RoleId equals role.Id
            where user.Id == userId
                && user.IsActive
                && userRole.IsActive
                && role.IsActive
                && role.IsDefault
                && role.IsProtected
                && role.Name == Roles.Owner
            select user.Id)
            .AnyAsync(cancellationToken);
    }

    public async Task<(Result Result, Guid RoleId)> CreateRoleAsync(
        Guid actorUserId,
        string roleName,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default)
    {
        var requestedCapabilities = capabilities.ToHashSet(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return (Result.Failure(["Role name is required."]), Guid.Empty);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
        var validation = ValidateGrant(
            actor,
            Capabilities.AccessRolesManage,
            requestedCapabilities);
        if (!validation.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            await WriteDeniedAsync(
                actor,
                AuditAction.CreateRole,
                Capabilities.AccessRolesManage,
                AuditResourceType.Role,
                null,
                validation.ErrorCode!,
                cancellationToken);
            return (validation, Guid.Empty);
        }

        var role = new ApplicationRole
        {
            Name = roleName.Trim(),
            IsActive = true,
            IsDefault = false,
            IsProtected = false,
        };
        var createResult = await _roleManager.CreateAsync(role);
        if (!createResult.Succeeded)
        {
            return (createResult.ToApplicationResult(), Guid.Empty);
        }

        _context.RolePermissions.AddRange(requestedCapabilities.Select(capability =>
            new RolePermission
            {
                RoleId = role.Id,
                PermissionKey = capability,
                IsActive = true,
            }));
        _auditService.StageSucceeded(new AuditEventDraft(
            actor,
            AuditAction.CreateRole,
            Capabilities.AccessRolesManage,
            AuditResourceType.Role,
            role.Id,
            null,
            null,
            [new AuditFieldChange(
                "Capabilities",
                null,
                JoinStable(requestedCapabilities))]));
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (Result.Success(), role.Id);
    }

    public async Task<Result> SetRoleCapabilitiesAsync(
        Guid actorUserId,
        Guid roleId,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default)
    {
        var requestedCapabilities = capabilities.ToHashSet(StringComparer.Ordinal);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            try
            {
                var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
                var validation = ValidateGrant(
                    actor,
                    Capabilities.AccessRolesManage,
                    requestedCapabilities);
                if (!validation.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetRoleCapabilities,
                        Capabilities.AccessRolesManage,
                        AuditResourceType.Role,
                        roleId,
                        validation.ErrorCode!,
                        cancellationToken);
                    return validation;
                }

                var role = await _context.Roles.SingleOrDefaultAsync(
                    candidate => candidate.Id == roleId,
                    cancellationToken);
                if (role is null || !role.IsActive)
                {
                    var result = Result.Failure(
                        AuditReasonCode.TargetNotFound,
                        ["The active role was not found."]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetRoleCapabilities,
                        Capabilities.AccessRolesManage,
                        AuditResourceType.Role,
                        roleId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                if (role.IsProtected
                    && !CapabilityCatalog.CriticalOwnerKeys.IsSubsetOf(requestedCapabilities))
                {
                    var result = Result.Failure(AuditReasonCode.ProtectedOwner, [
                        "The protected Owner role must retain critical access-management capabilities.",
                    ]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetRoleCapabilities,
                        Capabilities.AccessRolesManage,
                        AuditResourceType.Role,
                        roleId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                var mappings = await _context.RolePermissions
                    .Where(mapping => mapping.RoleId == roleId)
                    .ToListAsync(cancellationToken);
                var existingKeys = mappings
                    .Select(mapping => mapping.PermissionKey)
                    .ToHashSet(StringComparer.Ordinal);
                var beforeCapabilities = mappings
                    .Where(mapping => mapping.IsActive)
                    .Select(mapping => mapping.PermissionKey)
                    .ToArray();

                foreach (var mapping in mappings)
                {
                    mapping.IsActive = requestedCapabilities.Contains(mapping.PermissionKey);
                }

                _context.RolePermissions.AddRange(requestedCapabilities
                    .Where(capability => !existingKeys.Contains(capability))
                    .Select(capability => new RolePermission
                    {
                        RoleId = roleId,
                        PermissionKey = capability,
                        IsActive = true,
                    }));

                _auditService.StageSucceeded(new AuditEventDraft(
                    actor,
                    AuditAction.SetRoleCapabilities,
                    Capabilities.AccessRolesManage,
                    AuditResourceType.Role,
                    roleId,
                    null,
                    null,
                    [new AuditFieldChange(
                        "Capabilities",
                        JoinStable(beforeCapabilities),
                        JoinStable(requestedCapabilities))]));

                await _context.SaveChangesAsync(cancellationToken);
                await RotateSecurityStampsForRoleAsync(roleId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Result.Success();
            }
            catch (Exception exception) when (IsSerializationFailure(exception))
            {
                // await using disposes the transaction before the next attempt,
                // including when PostgreSQL has already aborted it during commit.
                _context.ChangeTracker.Clear();
                if (attempt == 3)
                {
                    return Result.Failure(["The role mapping changed concurrently. Retry the operation."]);
                }
            }
        }

        throw new InvalidOperationException("Role mapping retry loop exited unexpectedly.");
    }

    public async Task<Result> SetUserRolesAsync(
        Guid actorUserId,
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == userId)
        {
            var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
            var result = Result.Failure(
                AuditReasonCode.SelfAssignment,
                ["A User cannot change their own role assignments."]);
            await WriteDeniedAsync(
                actor,
                AuditAction.SetUserRoles,
                Capabilities.AccessUsersManage,
                AuditResourceType.User,
                userId,
                result.ErrorCode!,
                cancellationToken);
            return result;
        }

        var requestedRoleIds = roleIds.ToHashSet();
        if (requestedRoleIds.Count == 0)
        {
            var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
            var result = Result.Failure(
                AuditReasonCode.InvalidAssignment,
                ["At least one active role assignment is required."]);
            await WriteDeniedAsync(
                actor,
                AuditAction.SetUserRoles,
                Capabilities.AccessUsersManage,
                AuditResourceType.User,
                userId,
                result.ErrorCode!,
                cancellationToken);
            return result;
        }

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            try
            {
                var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
                var actorCapabilities = actor.Capabilities.ToHashSet(StringComparer.Ordinal);
                if (!actorCapabilities.Contains(Capabilities.AccessUsersManage))
                {
                    var result = Result.Failure(
                        AuditReasonCode.MissingCapability,
                        ["The actor lacks the capability to manage User access."]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetUserRoles,
                        Capabilities.AccessUsersManage,
                        AuditResourceType.User,
                        userId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                var roles = await _context.Roles
                    .Where(role => requestedRoleIds.Contains(role.Id) && role.IsActive)
                    .ToListAsync(cancellationToken);
                if (roles.Count != requestedRoleIds.Count)
                {
                    var result = Result.Failure(
                        AuditReasonCode.InvalidAssignment,
                        ["Every assigned role must exist and be active."]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetUserRoles,
                        Capabilities.AccessUsersManage,
                        AuditResourceType.User,
                        userId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                var grantedCapabilities = await (
                    from mapping in _context.RolePermissions
                    join permission in _context.PermissionDefinitions
                        on mapping.PermissionKey equals permission.Key
                    where requestedRoleIds.Contains(mapping.RoleId)
                        && mapping.IsActive
                        && permission.IsActive
                        && !permission.IsDeprecated
                    select mapping.PermissionKey)
                    .Distinct()
                    .ToListAsync(cancellationToken);
                if (grantedCapabilities.Any(capability => !CapabilityCatalog.IsKnown(capability)))
                {
                    var result = Result.Failure(
                        AuditReasonCode.UnknownCapability,
                        [UnknownCapabilityError]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetUserRoles,
                        Capabilities.AccessUsersManage,
                        AuditResourceType.User,
                        userId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                if (grantedCapabilities
                    .Any(capability => !actorCapabilities.Contains(capability)))
                {
                    var result = Result.Failure(
                        AuditReasonCode.GrantBeyondActor,
                        [GrantBeyondActorError]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetUserRoles,
                        Capabilities.AccessUsersManage,
                        AuditResourceType.User,
                        userId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                var user = await _context.Users.SingleOrDefaultAsync(
                    candidate => candidate.Id == userId,
                    cancellationToken);
                if (user is null)
                {
                    var result = Result.Failure(
                        AuditReasonCode.TargetNotFound,
                        ["User account was not found."]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetUserRoles,
                        Capabilities.AccessUsersManage,
                        AuditResourceType.User,
                        userId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                var assignments = await _context.UserRoles
                    .Where(userRole => userRole.UserId == userId)
                    .ToListAsync(cancellationToken);
                var activeProtectedOwnerRoleIds = await _context.Roles
                    .Where(role => role.IsActive && role.IsProtected && role.Name == Roles.Owner)
                    .Select(role => role.Id)
                    .ToListAsync(cancellationToken);
                var removesProtectedOwner = user.IsActive
                    && assignments.Any(assignment => assignment.IsActive
                        && activeProtectedOwnerRoleIds.Contains(assignment.RoleId))
                    && !requestedRoleIds.Overlaps(activeProtectedOwnerRoleIds);
                if (removesProtectedOwner && await CountActiveOwnersAsync(cancellationToken) <= 1)
                {
                    var result = Result.Failure(
                        AuditReasonCode.LastActiveOwner,
                        [LastActiveOwnerError]);
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(
                        actor,
                        AuditAction.SetUserRoles,
                        Capabilities.AccessUsersManage,
                        AuditResourceType.User,
                        userId,
                        result.ErrorCode!,
                        cancellationToken);
                    return result;
                }

                var existingRoleIds = assignments
                    .Select(assignment => assignment.RoleId)
                    .ToHashSet();
                var beforeRoleIds = assignments
                    .Where(assignment => assignment.IsActive)
                    .Select(assignment => assignment.RoleId)
                    .ToArray();
                foreach (var assignment in assignments)
                {
                    assignment.IsActive = requestedRoleIds.Contains(assignment.RoleId);
                }

                _context.UserRoles.AddRange(requestedRoleIds
                    .Where(roleId => !existingRoleIds.Contains(roleId))
                    .Select(roleId => new ApplicationUserRole
                    {
                        UserId = userId,
                        RoleId = roleId,
                        IsActive = true,
                    }));

                _auditService.StageSucceeded(new AuditEventDraft(
                    actor,
                    AuditAction.SetUserRoles,
                    Capabilities.AccessUsersManage,
                    AuditResourceType.User,
                    userId,
                    null,
                    null,
                    [new AuditFieldChange(
                        "RoleIds",
                        JoinStable(beforeRoleIds),
                        JoinStable(requestedRoleIds))]));

                await _context.SaveChangesAsync(cancellationToken);
                var stampResult = await _userManager.UpdateSecurityStampAsync(user);
                if (!stampResult.Succeeded)
                {
                    return stampResult.ToApplicationResult();
                }

                await transaction.CommitAsync(cancellationToken);
                return Result.Success();
            }
            catch (Exception exception) when (IsSerializationFailure(exception))
            {
                // await using disposes the transaction before the next attempt,
                // including when PostgreSQL has already aborted it during commit.
                _context.ChangeTracker.Clear();
                if (attempt == 3)
                {
                    return Result.Failure(["User role assignments changed concurrently. Retry the operation."]);
                }
            }
        }

        throw new InvalidOperationException("User role assignment retry loop exited unexpectedly.");
    }

    public async Task<Result> SetUserPropertyScopesAsync(
        Guid actorUserId,
        Guid userId,
        IReadOnlyCollection<Guid> propertyIds,
        CancellationToken cancellationToken = default)
    {
        var requestedIds = propertyIds.ToHashSet();
        var action = AuditAction.SetUserPropertyScopes;
        if (actorUserId == userId)
        {
            var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
            var result = Result.Failure(AuditReasonCode.SelfAssignment,
                ["A User cannot change their own Property scope."]);
            await WriteDeniedAsync(actor, action, Capabilities.AccessUsersManage,
                AuditResourceType.User, userId, result.ErrorCode!, cancellationToken);
            return result;
        }

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            try
            {
                var actor = await GetAccessSnapshotAsync(actorUserId, cancellationToken);
                Result? denial = null;
                if (!actor.Capabilities.Contains(Capabilities.AccessUsersManage, StringComparer.Ordinal))
                    denial = Result.Failure(AuditReasonCode.MissingCapability,
                        ["The actor lacks the capability to manage User access."]);

                var actorScope = denial is null
                    ? await _propertyScopeResolver.ResolveAsync(actorUserId, cancellationToken)
                    : new PropertyScope(false, new HashSet<Guid>());
                if (denial is null && !actorScope.HasGlobalAccess
                    && requestedIds.Any(id => !actorScope.PropertyIds.Contains(id)))
                    denial = Result.Failure(AuditReasonCode.PropertyScopeBeyondActor,
                        ["The actor cannot assign a Property outside their own scope."]);

                var target = denial is null
                    ? await _context.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken)
                    : null;
                if (denial is null && target is null)
                    denial = Result.Failure(AuditReasonCode.TargetNotFound, ["User account was not found."]);

                var targetIsOwner = target is not null && await (
                    from assignment in _context.UserRoles
                    join role in _context.Roles on assignment.RoleId equals role.Id
                    where assignment.UserId == userId && assignment.IsActive && role.IsActive
                        && role.IsDefault && role.IsProtected && role.Name == Roles.Owner
                    select role.Id).AnyAsync(cancellationToken);
                if (denial is null && targetIsOwner && requestedIds.Count > 0)
                    denial = Result.Failure(AuditReasonCode.ProtectedOwner,
                        ["The protected Owner has global scope and cannot receive explicit Property assignments."]);

                var currentAssignments = denial is null
                    ? await _context.UserPropertyScopes
                        .Where(scope => scope.UserId == userId).ToListAsync(cancellationToken)
                    : [];
                var existingActivePropertyIds = currentAssignments
                    .Where(scope => scope.IsActive)
                    .Select(scope => scope.PropertyId)
                    .ToHashSet();
                var requestedProperties = denial is null
                    ? await _context.Properties.Where(property => requestedIds.Contains(property.Id))
                        .ToListAsync(cancellationToken)
                    : [];
                if (denial is null && requestedProperties.Count != requestedIds.Count)
                    denial = Result.Failure(AuditReasonCode.TargetNotFound,
                        ["One or more Properties were not found or are outside the actor's scope."]);
                if (denial is null && requestedProperties.Any(property =>
                    property.Status != Domain.Properties.PropertyStatus.Active
                    && !existingActivePropertyIds.Contains(property.Id)))
                    denial = Result.Failure(AuditReasonCode.InactiveProperty,
                        ["Newly assigned Properties must be active."]);

                if (denial is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    await WriteDeniedAsync(actor, action, Capabilities.AccessUsersManage,
                        AuditResourceType.User, userId, denial.ErrorCode!, cancellationToken);
                    return denial;
                }

                var rows = currentAssignments;
                var before = rows.Where(scope => scope.IsActive).Select(scope => scope.PropertyId).ToArray();
                var byProperty = rows.ToDictionary(scope => scope.PropertyId);
                var now = DateTimeOffset.UtcNow;
                foreach (var row in rows)
                {
                    row.IsActive = requestedIds.Contains(row.PropertyId);
                    row.DeactivatedAtUtc = row.IsActive ? null : now;
                    row.DeactivatedByUserId = row.IsActive ? null : actorUserId;
                }
                _context.UserPropertyScopes.AddRange(requestedIds.Where(id => !byProperty.ContainsKey(id))
                    .Select(id => new UserPropertyScope
                    {
                        UserId = userId, PropertyId = id, IsActive = true,
                        AssignedAtUtc = now, AssignedByUserId = actorUserId,
                    }));

                _auditService.StageSucceeded(new AuditEventDraft(actor, action,
                    Capabilities.AccessUsersManage, AuditResourceType.User, userId, null, null,
                    [new AuditFieldChange("PropertyIds", JoinStable(before), JoinStable(requestedIds))]));
                var stampResult = await _userManager.UpdateSecurityStampAsync(target!);
                if (!stampResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    _context.ChangeTracker.Clear();
                    return stampResult.ToApplicationResult();
                }
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Result.Success();
            }
            catch (Exception exception) when (IsSerializationFailure(exception))
            {
                _context.ChangeTracker.Clear();
                if (attempt == 3)
                    return Result.Failure(["User Property scope changed concurrently. Retry the operation."]);
            }
        }
        throw new InvalidOperationException("Property scope retry loop exited unexpectedly.");
    }

    private static Result ValidateGrant(
        AuditActorSnapshot actor,
        string managementCapability,
        IReadOnlySet<string> requestedCapabilities)
    {
        if (requestedCapabilities.Any(capability => !CapabilityCatalog.IsKnown(capability)))
        {
            return Result.Failure(AuditReasonCode.UnknownCapability, [UnknownCapabilityError]);
        }

        var actorCapabilities = actor.Capabilities.ToHashSet(StringComparer.Ordinal);
        if (!actorCapabilities.Contains(managementCapability))
        {
            return Result.Failure(
                AuditReasonCode.MissingCapability,
                ["The actor lacks the required access-management capability."]);
        }

        if (requestedCapabilities.Any(capability => !actorCapabilities.Contains(capability)))
        {
            return Result.Failure(AuditReasonCode.GrantBeyondActor, [GrantBeyondActorError]);
        }

        return Result.Success();
    }

    private Task WriteDeniedAsync(
        AuditActorSnapshot actor,
        string action,
        string requiredCapability,
        string resourceType,
        Guid? resourceId,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        return _auditService.WriteDeniedAsync(new AuditEventDraft(
            actor,
            action,
            requiredCapability,
            resourceType,
            resourceId,
            null,
            null,
            Array.Empty<AuditFieldChange>(),
            reasonCode), cancellationToken);
    }

    private static string JoinStable(IEnumerable<string> values)
    {
        return string.Join(',', values.OrderBy(value => value, StringComparer.Ordinal));
    }

    private static string JoinStable(IEnumerable<Guid> values)
    {
        return string.Join(',', values.Order().Select(value => value.ToString("D")));
    }

    private IQueryable<string> ActiveCapabilitiesQuery(Guid userId)
    {
        return
            from userRole in _context.UserRoles
            join role in _context.Roles on userRole.RoleId equals role.Id
            join rolePermission in _context.RolePermissions on role.Id equals rolePermission.RoleId
            join permission in _context.PermissionDefinitions
                on rolePermission.PermissionKey equals permission.Key
            where userRole.UserId == userId
                && userRole.IsActive
                && role.IsActive
                && rolePermission.IsActive
                && permission.IsActive
                && !permission.IsDeprecated
            select permission.Key;
    }

    private Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken)
    {
        return (
            from user in _context.Users
            join userRole in _context.UserRoles on user.Id equals userRole.UserId
            join role in _context.Roles on userRole.RoleId equals role.Id
            where user.IsActive
                && userRole.IsActive
                && role.IsActive
                && role.IsProtected
                && role.Name == Roles.Owner
            select user.Id)
            .Distinct()
            .CountAsync(cancellationToken);
    }

    private async Task RotateSecurityStampsForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken)
    {
        var userIds = await _context.UserRoles
            .Where(userRole => userRole.RoleId == roleId && userRole.IsActive)
            .Select(userRole => userRole.UserId)
            .ToListAsync(cancellationToken);

        foreach (var userId in userIds)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString("D"));
            if (user is null)
            {
                continue;
            }

            var result = await _userManager.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Access invalidation failed for User '{userId}'.");
            }
        }
    }

    private static bool IsSerializationFailure(Exception exception)
    {
        return exception is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure }
            || (exception.InnerException is not null && IsSerializationFailure(exception.InnerException));
    }
}

using System.Data;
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

    public AccessService(
        ApplicationDbContext context,
        RoleManager<ApplicationRole> roleManager,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _roleManager = roleManager;
        _userManager = userManager;
    }

    public async Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        string userId,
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
        string userId,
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

    public async Task<(Result Result, string RoleId)> CreateRoleAsync(
        string actorUserId,
        string roleName,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default)
    {
        var requestedCapabilities = capabilities.ToHashSet(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return (Result.Failure(["Role name is required."]), string.Empty);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var validation = await ValidateGrantAsync(
            actorUserId,
            Capabilities.AccessRolesManage,
            requestedCapabilities,
            cancellationToken);
        if (!validation.Succeeded)
        {
            return (validation, string.Empty);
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
            return (createResult.ToApplicationResult(), string.Empty);
        }

        _context.RolePermissions.AddRange(requestedCapabilities.Select(capability =>
            new RolePermission
            {
                RoleId = role.Id,
                PermissionKey = capability,
                IsActive = true,
            }));
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (Result.Success(), role.Id);
    }

    public async Task<Result> SetRoleCapabilitiesAsync(
        string actorUserId,
        string roleId,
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
                var validation = await ValidateGrantAsync(
                    actorUserId,
                    Capabilities.AccessRolesManage,
                    requestedCapabilities,
                    cancellationToken);
                if (!validation.Succeeded)
                {
                    return validation;
                }

                var role = await _context.Roles.SingleOrDefaultAsync(
                    candidate => candidate.Id == roleId,
                    cancellationToken);
                if (role is null || !role.IsActive)
                {
                    return Result.Failure(["The active role was not found."]);
                }

                if (role.IsProtected
                    && !CapabilityCatalog.CriticalOwnerKeys.IsSubsetOf(requestedCapabilities))
                {
                    return Result.Failure([
                        "The protected Owner role must retain critical access-management capabilities.",
                    ]);
                }

                var mappings = await _context.RolePermissions
                    .Where(mapping => mapping.RoleId == roleId)
                    .ToListAsync(cancellationToken);
                var existingKeys = mappings
                    .Select(mapping => mapping.PermissionKey)
                    .ToHashSet(StringComparer.Ordinal);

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

                await _context.SaveChangesAsync(cancellationToken);
                await RotateSecurityStampsForRoleAsync(roleId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Result.Success();
            }
            catch (Exception exception) when (IsSerializationFailure(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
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
        string actorUserId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == userId)
        {
            return Result.Failure(["A User cannot change their own role assignments."]);
        }

        var requestedRoleIds = roleIds.ToHashSet(StringComparer.Ordinal);
        if (requestedRoleIds.Count == 0)
        {
            return Result.Failure(["At least one active role assignment is required."]);
        }

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            try
            {
                var actorCapabilities = (await ActiveCapabilitiesQuery(actorUserId)
                        .Distinct()
                        .ToListAsync(cancellationToken))
                    .Where(CapabilityCatalog.IsKnown)
                    .ToHashSet(StringComparer.Ordinal);
                if (!actorCapabilities.Contains(Capabilities.AccessUsersManage))
                {
                    return Result.Failure(["The actor lacks the capability to manage User access."]);
                }

                var roles = await _context.Roles
                    .Where(role => requestedRoleIds.Contains(role.Id) && role.IsActive)
                    .ToListAsync(cancellationToken);
                if (roles.Count != requestedRoleIds.Count)
                {
                    return Result.Failure(["Every assigned role must exist and be active."]);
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
                    return Result.Failure([UnknownCapabilityError]);
                }

                if (grantedCapabilities
                    .Any(capability => !actorCapabilities.Contains(capability)))
                {
                    return Result.Failure([GrantBeyondActorError]);
                }

                var user = await _context.Users.SingleOrDefaultAsync(
                    candidate => candidate.Id == userId,
                    cancellationToken);
                if (user is null)
                {
                    return Result.Failure(["User account was not found."]);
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
                    return Result.Failure([LastActiveOwnerError]);
                }

                var existingRoleIds = assignments
                    .Select(assignment => assignment.RoleId)
                    .ToHashSet(StringComparer.Ordinal);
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
                await transaction.RollbackAsync(cancellationToken);
                _context.ChangeTracker.Clear();
                if (attempt == 3)
                {
                    return Result.Failure(["User role assignments changed concurrently. Retry the operation."]);
                }
            }
        }

        throw new InvalidOperationException("User role assignment retry loop exited unexpectedly.");
    }

    private async Task<Result> ValidateGrantAsync(
        string actorUserId,
        string managementCapability,
        IReadOnlySet<string> requestedCapabilities,
        CancellationToken cancellationToken)
    {
        if (requestedCapabilities.Any(capability => !CapabilityCatalog.IsKnown(capability)))
        {
            return Result.Failure([UnknownCapabilityError]);
        }

        var actorCapabilities = await GetCapabilitiesAsync(actorUserId, cancellationToken);
        if (!actorCapabilities.Contains(managementCapability))
        {
            return Result.Failure(["The actor lacks the required access-management capability."]);
        }

        if (requestedCapabilities.Any(capability => !actorCapabilities.Contains(capability)))
        {
            return Result.Failure([GrantBeyondActorError]);
        }

        return Result.Success();
    }

    private IQueryable<string> ActiveCapabilitiesQuery(string userId)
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
        string roleId,
        CancellationToken cancellationToken)
    {
        var userIds = await _context.UserRoles
            .Where(userRole => userRole.RoleId == roleId && userRole.IsActive)
            .Select(userRole => userRole.UserId)
            .ToListAsync(cancellationToken);

        foreach (var userId in userIds)
        {
            var user = await _userManager.FindByIdAsync(userId);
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

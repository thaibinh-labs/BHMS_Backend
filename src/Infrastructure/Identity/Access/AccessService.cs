using System.Data;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using FluentValidation.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService(
    ApplicationDbContext context,
    RoleManager<ApplicationRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IAuditService auditService,
    TimeProvider timeProvider,
    IHostEnvironment environment) : IAccessService
{
    public const string LastActiveOwnerError =
        "At least one active User must retain the protected Owner role.";

    public const string UnknownCapabilityError = "Every capability must exist in the code-owned catalog.";

    public const string GrantBeyondActorError = "The actor cannot grant capabilities outside their effective access.";

    public Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        OwnerUsers().AnyAsync(user => user.Id == userId, cancellationToken);

    private IQueryable<ApplicationUser> OwnerUsers() => ProtectedOwnerResolver.ActiveUsers(context);

    private IQueryable<string> RoleCapabilities(Guid roleId) =>
        from mapping in context.RolePermissions
        join permission in context.PermissionDefinitions on mapping.PermissionKey equals permission.Key
        where mapping.RoleId == roleId && mapping.IsActive && permission.IsActive && !permission.IsDeprecated
        select permission.Key;

    public async Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        (await GetAccessSnapshotAsync(userId, cancellationToken)).Capabilities.ToHashSet(StringComparer.Ordinal);

    public async Task<bool> HasCapabilityAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default) =>
        CapabilityCatalog.IsKnown(capability)
            && (await GetAccessSnapshotAsync(userId, cancellationToken)).Capabilities.Contains(capability);

    public async Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await LockUsersAsync([userId], false, cancellationToken);

        if (!await HasGlobalPropertyAccessAsync(userId, cancellationToken))
        {
            return new AuditActorSnapshot(
                AuditActorKind.User,
                userId,
                [],
                []);
        }

        var role = await context.Roles.AsNoTracking().SingleAsync(
            candidate => candidate.IsDefault
                && candidate.IsProtected
                && candidate.Name == Roles.Owner
                && candidate.PropertyId == null,
            cancellationToken);
        await LockRoleAsync(role.Id, false, cancellationToken);
        var capabilities = (await RoleCapabilities(role.Id).ToArrayAsync(cancellationToken))
            .Where(CapabilityCatalog.IsKnown).Order(StringComparer.Ordinal).ToArray();

        return new AuditActorSnapshot(
            AuditActorKind.User,
            userId,
            [new AuditActorRole(role.Id, role.Name!)],
            capabilities);
    }

    public Task<Guid> GetAccessVersionAsync(Guid userId, CancellationToken cancellationToken = default) =>
        context.Users.Where(user => user.Id == userId).Select(user => user.AccessVersion).SingleAsync(cancellationToken);

    public Task<PropertyAccess> GetPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken = default) =>
        ReadPropertyAccessAsync(
            userId,
            propertyId,
            true,
            cancellationToken);

    private async Task<PropertyAccess> ReadPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        bool requireActive,
        CancellationToken cancellationToken)
    {
        await LockUsersAsync([userId], false, cancellationToken);
        var user = await context.Users.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);

        if (user is null || requireActive && !user.IsActive)
        {
            throw new UnauthorizedAccessException();
        }

        if (await HasGlobalPropertyAccessAsync(userId, cancellationToken))
        {
            if (!await context.Properties.AnyAsync(property => property.Id == propertyId, cancellationToken))
            {
                throw new NotFoundException("Property", propertyId.ToString("D"));
            }

            var actor = await GetAccessSnapshotAsync(userId, cancellationToken);
            var role = actor.Roles.Single();

            return new PropertyAccess(
                propertyId,
                role.Id,
                role.Name,
                actor.Capabilities,
                [],
                actor.Capabilities,
                user.AccessVersion,
                true);
        }

        var assignment = await context.UserPropertyScopes.AsNoTracking().SingleOrDefaultAsync(
            candidate =>
                candidate.UserId == userId && candidate.PropertyId == propertyId && candidate.IsActive,
            cancellationToken);

        if (assignment is null)
        {
            throw new NotFoundException("Property", propertyId.ToString("D"));
        }

        var roleId = assignment.RoleId;
        await LockRoleAsync(roleId, false, cancellationToken);
        var assignedRole = await context.Roles.AsNoTracking()
            .SingleOrDefaultAsync(role => role.Id == roleId, cancellationToken);

        if (assignedRole is null || !CanAssign(assignedRole, propertyId))
        {
            throw new NotFoundException("Property", propertyId.ToString("D"));
        }

        var baseline = (await RoleCapabilities(roleId).ToArrayAsync(cancellationToken))
            .Where(CapabilityCatalog.IsPropertyEligible).Order(StringComparer.Ordinal).ToArray();
        var grants = (await (from grant in context.UserPropertyGrants
                             join permission in context.PermissionDefinitions on grant.CapabilityKey equals permission.Key
                             where grant.UserId == userId
            && grant.PropertyId == propertyId
            && grant.IsActive
            && permission.IsActive
            && !permission.IsDeprecated
                             select grant.CapabilityKey).ToArrayAsync(cancellationToken))
            .Where(CapabilityCatalog.IsPropertyEligible).Order(StringComparer.Ordinal).ToArray();

        return new PropertyAccess(
            propertyId,
            roleId,
            assignedRole.DisplayName ?? assignedRole.Name,
            baseline,
            grants,
            baseline.Union(grants, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            user.AccessVersion,
            false);
    }

    private static bool CanAssign(ApplicationRole role, Guid propertyId) =>
        role.IsActive
            && !role.IsProtected
            && (role.PropertyId == propertyId && !role.IsDefault
            || role.PropertyId == null && role.IsDefault && role.Name is Roles.Manager or Roles.CashierAccountant);

    public async Task<PropertyScope> GetPropertyScopeAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default)
    {
        if (!CapabilityCatalog.IsKnown(capability))
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        await LockUsersAsync([userId], false, cancellationToken);

        if (!await context.Users.AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken))
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        if (await HasGlobalPropertyAccessAsync(userId, cancellationToken))
        {
            return new PropertyScope(
                await HasCapabilityAsync(userId, capability, cancellationToken),
                new HashSet<Guid>());
        }

        if (!CapabilityCatalog.IsPropertyEligible(capability))
        {
            return new PropertyScope(false, new HashSet<Guid>());
        }

        var allowed = ReadableMembershipPropertyIds(userId, capability);

        return new PropertyScope(false, await allowed.ToHashSetAsync(cancellationToken));
    }

    public Task<bool> HasProtectedOwnerAssignmentAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return ProtectedOwnerResolver.Assignments(context)
            .AnyAsync(assignment => assignment.UserId == userId, cancellationToken);
    }

    public Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken = default)
    {
        return ProtectedOwnerResolver.ActiveUsers(context)
            .Select(user => user.Id)
            .Distinct()
            .CountAsync(cancellationToken);
    }

    public Task<bool> HasReadableMembershipAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        // Reactivation needs membership facts independently of the account's inactive status.
        return ReadableMembershipPropertyIds(userId, Capabilities.PropertyRead).AnyAsync(cancellationToken);
    }

    private IQueryable<Guid> ReadableMembershipPropertyIds(Guid userId, string capability)
    {
        var candidates = from scope in context.UserPropertyScopes
                         join role in context.Roles on scope.RoleId equals role.Id
                         where scope.UserId == userId && scope.IsActive && role.IsActive && !role.IsProtected
            && (role.PropertyId == scope.PropertyId && !role.IsDefault
            || role.PropertyId == null
            && role.IsDefault
            && (role.Name == Roles.Manager || role.Name == Roles.CashierAccountant))
                         select new { scope.PropertyId, RoleId = role.Id };
        var allowed = from candidate in candidates
                      where (from mapping in context.RolePermissions
                             join permission in context.PermissionDefinitions on mapping.PermissionKey equals permission.Key
                             where mapping.RoleId == candidate.RoleId
            && mapping.IsActive
            && permission.IsActive
            && !permission.IsDeprecated
            && permission.Key == capability
                             select mapping.RoleId).Any()
            || (from grant in context.UserPropertyGrants
                join permission in context.PermissionDefinitions on grant.CapabilityKey equals permission.Key
                where grant.UserId == userId
            && grant.PropertyId == candidate.PropertyId
            && grant.IsActive
            && permission.IsActive
            && !permission.IsDeprecated
            && permission.Key == capability
                select grant.UserId).Any()
                      select candidate.PropertyId;

        return allowed;
    }

    private async Task LockUsersAsync(
        IEnumerable<Guid> ids,
        bool write,
        CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            return;
        }

        foreach (var id in ids.Distinct().Order())
        {
            if (write)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR UPDATE",
                    cancellationToken);
            }
            else
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR SHARE",
                    cancellationToken);
            }
        }
    }

    private async Task LockRoleAsync(
        Guid id,
        bool write,
        CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            return;
        }

        if (write)
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"AspNetRoles\" WHERE \"Id\" = {id} FOR UPDATE",
                cancellationToken);
        }
        else
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"AspNetRoles\" WHERE \"Id\" = {id} FOR SHARE",
                cancellationToken);
        }
    }

    private async Task InvalidateAsync(
        Guid userId,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var user = await context.Users.SingleAsync(candidate => candidate.Id == userId, cancellationToken);
        user.AccessVersion = Guid.NewGuid();
        user.LastModifiedAtUtc = timeProvider.GetUtcNow();
        user.LastModifiedByUserId = actorId;
        var result = await userManager.UpdateSecurityStampAsync(user);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Access invalidation failed.");
        }
    }

    private static void Validate(
        bool valid,
        string field,
        string message)
    {
        if (!valid)
        {
            throw new ValidationException([new ValidationFailure(field, message)]);
        }
    }

    private async Task<AuditActorSnapshot> RequireManagementAsync(
        Guid actorId,
        Guid? propertyId,
        string capability,
        CancellationToken cancellationToken)
    {
        var global = await GetAccessSnapshotAsync(actorId, cancellationToken);

        if (await HasGlobalPropertyAccessAsync(actorId, cancellationToken))
        {
            if (!global.Capabilities.Contains(capability))
            {
                throw new ForbiddenAccessException();
            }

            return global;
        }

        if (propertyId is null)
        {
            throw new ForbiddenAccessException();
        }

        var access = await GetPropertyAccessAsync(actorId, propertyId.Value, cancellationToken);

        if (!access.EffectiveCapabilities.Contains(capability))
        {
            throw new ForbiddenAccessException();
        }

        return access.ToAuditActor(actorId);
    }

    private async Task<T> ChangeAsync<T>(
        Guid actorId,
        Guid? propertyId,
        AuditOperationDefinition operation,
        Guid? resourceId,
        Func<AuditActorSnapshot, Task<T>> change,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var transaction = await context.Database
                .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            AuditActorSnapshot? actor = null;

            try
            {
                actor = await RequireManagementAsync(
                    actorId,
                    propertyId,
                    operation.RequiredCapability!,
                    cancellationToken);
                var result = await change(actor);
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return result;
            }
            catch (Exception exception) when (IsRetryable(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                context.ChangeTracker.Clear();

                if (attempt == 3)
                {
                    throw new ConflictException(
                        ConflictKind.Concurrency,
                        "Access changed concurrently. Reload and retry.");
                }
            }
            catch (Exception exception) when (exception is ForbiddenAccessException
                or NotFoundException
                or ValidationException)
            {
                await transaction.RollbackAsync(cancellationToken);

                context.ChangeTracker.Clear();
                actor ??= await GetAccessSnapshotAsync(actorId, cancellationToken);

                var reason = exception is NotFoundException
                    ? AuditReasonCode.TargetNotFound
                    : exception is ValidationException
                    ? AuditReasonCode.InvalidAssignment
                    : AuditReasonCode.MissingCapability;

                await auditService.WriteDeniedAsync(
                    AuditEventFactory.Denied(
                        operation,
                        actor,
                        resourceId,
                        propertyId,
                        reason),
                    cancellationToken);

                throw;
            }
        }

        throw new InvalidOperationException("Access retry loop exited unexpectedly.");
    }

    private static bool IsRetryable(Exception exception) =>
        exception is DbUpdateConcurrencyException
            || exception is PostgresException
            {
                SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
            }
            || exception.InnerException is not null && IsRetryable(exception.InnerException);

    private void Stage(
        AuditActorSnapshot actor,
        AuditOperationDefinition operation,
        Guid id,
        Guid? propertyId,
        IReadOnlyCollection<AuditFieldChange> changes) =>
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                operation,
                actor,
                id,
                propertyId,
                changes));
}

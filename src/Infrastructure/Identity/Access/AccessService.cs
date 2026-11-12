using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService(
    ApplicationDbContext context,
    RoleManager<ApplicationRole> roleManager,
    UserManager<ApplicationUser> userManager,
    IAuditService auditService,
    TimeProvider timeProvider,
    IHostEnvironment environment,
    IDatabaseExceptionClassifier databaseExceptions,
    MutationExecutor mutations
) : IAccessService
{
    public Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => OwnerUsers().AnyAsync(user => user.Id == userId, cancellationToken);

    private IQueryable<ApplicationUser> OwnerUsers() => ProtectedOwnerResolver.ActiveUsers(context);

    private IQueryable<string> RoleCapabilities(Guid roleId) =>
        from mapping in context.RolePermissions
        join permission in context.PermissionDefinitions
            on mapping.PermissionKey equals permission.Key
        where
            mapping.RoleId == roleId
            && mapping.IsActive
            && permission.IsActive
            && !permission.IsDeprecated
        select permission.Key;

    public async Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) =>
        (await GetAccessSnapshotAsync(userId, cancellationToken)).Capabilities.ToHashSet(
            StringComparer.Ordinal
        );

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
        await LockUsersAsync([userId], false, cancellationToken);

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
        await LockRoleAsync(role.Id, false, cancellationToken);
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

    private async Task<Result<PropertyAccess>> ReadPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        bool requireActive,
        CancellationToken cancellationToken
    )
    {
        await LockUsersAsync([userId], false, cancellationToken);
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
        await LockRoleAsync(roleId, false, cancellationToken);
        var assignedRole = await context
            .Roles.AsNoTracking()
            .SingleOrDefaultAsync(role => role.Id == roleId, cancellationToken);

        if (assignedRole is null || !CanAssign(assignedRole, propertyId))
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

    private static bool CanAssign(ApplicationRole role, Guid propertyId) =>
        role.IsActive
        && !role.IsProtected
        && (
            role.PropertyId == propertyId && !role.IsDefault
            || role.PropertyId == null
                && role.IsDefault
                && role.Name is Roles.Manager or Roles.CashierAccountant
        );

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

        await LockUsersAsync([userId], false, cancellationToken);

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
        var candidates =
            from scope in context.UserPropertyScopes
            join role in context.Roles on scope.RoleId equals role.Id
            where
                scope.UserId == userId
                && scope.IsActive
                && role.IsActive
                && !role.IsProtected
                && (
                    role.PropertyId == scope.PropertyId && !role.IsDefault
                    || role.PropertyId == null
                        && role.IsDefault
                        && (role.Name == Roles.Manager || role.Name == Roles.CashierAccountant)
                )
            select new { scope.PropertyId, RoleId = role.Id };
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

    private async Task LockUsersAsync(
        IEnumerable<Guid> ids,
        bool write,
        CancellationToken cancellationToken
    )
    {
        if (context.Database.CurrentTransaction is null)
        {
            // A write lock outside a transaction would protect nothing; read locks are optional.
            if (write)
            {
                throw new InvalidOperationException("A write lock needs an open transaction.");
            }

            return;
        }

        foreach (var id in ids.Distinct().Order())
        {
            if (write)
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR UPDATE",
                    cancellationToken
                );
            }
            else
            {
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR SHARE",
                    cancellationToken
                );
            }
        }
    }

    private async Task LockRoleAsync(Guid id, bool write, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            // A write lock outside a transaction would protect nothing; read locks are optional.
            if (write)
            {
                throw new InvalidOperationException("A write lock needs an open transaction.");
            }

            return;
        }

        if (write)
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"AspNetRoles\" WHERE \"Id\" = {id} FOR UPDATE",
                cancellationToken
            );
        }
        else
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"AspNetRoles\" WHERE \"Id\" = {id} FOR SHARE",
                cancellationToken
            );
        }
    }

    private async Task InvalidateAsync(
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

    private async Task<Result<AuditActorSnapshot>> RequireManagementAsync(
        Guid actorId,
        Guid? propertyId,
        string capability,
        CancellationToken cancellationToken
    )
    {
        var global = await GetAccessSnapshotAsync(actorId, cancellationToken);

        if (await HasGlobalPropertyAccessAsync(actorId, cancellationToken))
        {
            if (!global.Capabilities.Contains(capability))
            {
                return Result<AuditActorSnapshot>.Failure(AccessErrors.Forbidden());
            }

            return Result<AuditActorSnapshot>.Success(global);
        }

        if (propertyId is null)
        {
            return Result<AuditActorSnapshot>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.GlobalPropertyScopeRequired)
            );
        }

        var accessResult = await GetPropertyAccessAsync(
            actorId,
            propertyId.Value,
            cancellationToken
        );
        if (accessResult.IsFailure)
        {
            return Result<AuditActorSnapshot>.Failure(accessResult.Error);
        }
        var access = accessResult.Value;

        if (!access.EffectiveCapabilities.Contains(capability))
        {
            return Result<AuditActorSnapshot>.Failure(AccessErrors.Forbidden());
        }

        return Result<AuditActorSnapshot>.Success(access.ToAuditActor(actorId));
    }

    private Task<TOutcome> ChangeAsync<TOutcome>(
        Guid actorId,
        Guid? propertyId,
        AuditOperationDefinition operation,
        Guid? resourceId,
        Func<AuditActorSnapshot, Task<TOutcome>> change,
        CancellationToken cancellationToken,
        Func<Task<Result<AuditActorSnapshot>>>? authorize = null
    )
        where TOutcome : IApplicationResult<TOutcome>
    {
        var execution = new MutationExecution<TOutcome, TOutcome>(
            MutationProfile.Access,
            MutateAsync,
            outcome => outcome
        )
        {
            TranslateConstraint = exception =>
                operation.Action == AuditAction.CreateRole
                && databaseExceptions.IsUniqueConstraintViolation(
                    exception,
                    DatabaseConstraintNames.RoleNameUnique
                )
                    ? AccessErrors.DuplicateRole()
                    : null,
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<TOutcome>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            var authorization = authorize is null
                ? await RequireManagementAsync(
                    actorId,
                    propertyId,
                    operation.RequiredCapability!,
                    token
                )
                : await authorize();
            if (authorization.IsFailure)
            {
                if (authorization.Error.DenialReasonCode is not null)
                {
                    // Capture the actor before rollback; preserve visibility checks before write authorization.
                    var deniedActor = await GetAccessSnapshotAsync(actorId, token);
                    MutationAudit.Capture(attempt, operation, deniedActor, resourceId, propertyId);
                }
                return Result<TOutcome>.Failure(authorization.Error);
            }
            var actor = authorization.Value;
            MutationAudit.Capture(attempt, operation, actor, resourceId, propertyId);
            var result = await change(actor);
            if (result.IsFailure)
            {
                // The Identity translator and database classifier return neutral technical conflicts.
                return
                    result.Error.Kind == ApplicationErrorKind.Concurrency
                    && result.Error.DenialReasonCode == AuditReasonCode.AccessConcurrencyConflict
                    ? attempt.RejectStaleRevision<TOutcome>(
                        AuditReasonCode.AccessConcurrencyConflict
                    )
                    : Result<TOutcome>.Failure(result.Error);
            }
            return Result<TOutcome>.Success(result);
        }
    }

    private void Stage(
        AuditActorSnapshot actor,
        AuditOperationDefinition operation,
        Guid id,
        Guid? propertyId,
        IReadOnlyCollection<AuditFieldChange> changes
    ) =>
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(operation, actor, id, propertyId, changes)
        );
}

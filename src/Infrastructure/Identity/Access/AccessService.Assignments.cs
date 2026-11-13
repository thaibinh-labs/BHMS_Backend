using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public async Task<Result<UserAccessDto>> GetUserAccessAsync(
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        var management = await RequireManagementAsync(
            actorId,
            null,
            Capabilities.AccessUsersManage,
            cancellationToken
        );
        if (management.IsFailure)
        {
            return Result<UserAccessDto>.Failure(management.Error);
        }

        return await ReadUserAccessAsync(userId, cancellationToken);
    }

    private async Task<Result<UserAccessDto>> ReadUserAccessAsync(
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
            return Result<UserAccessDto>.Failure(AccessErrors.NotFound(ResourceNames.User, userId));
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

        return Result<UserAccessDto>.Success(
            new UserAccessDto(userId, version.Value, isGlobalOwner, assignments)
        );
    }

    public async Task<Result<PropertyAccess>> GetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        var management = await RequireManagementAsync(
            actorId,
            propertyId,
            Capabilities.AccessUsersManage,
            cancellationToken
        );
        if (management.IsFailure)
        {
            return Result<PropertyAccess>.Failure(management.Error);
        }

        return await ReadPropertyAccessAsync(userId, propertyId, false, cancellationToken);
    }

    public Task<Result<UserAccessDto>> SetUserAccessAsync(
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default
    ) =>
        ChangeAsync(
            actorId,
            null,
            AccessAuditDefinitions.For(AuditAction.ReplaceUserAccess),
            userId,
            async actor =>
            {
                if (actorId == userId)
                {
                    return Result<UserAccessDto>.Failure(
                        AccessErrors.Forbidden(AuditReasonCode.SelfAssignment)
                    );
                }

                var shape = AccessInputRules.Assignments(assignments);
                if (shape.IsFailure)
                {
                    return Result<UserAccessDto>.Failure(shape.Error);
                }
                await context.LockAsync<ApplicationUser>(
                    [actorId, userId],
                    true,
                    cancellationToken
                );

                var targetResult = await GetTargetAsync(userId, version, cancellationToken);
                if (targetResult.IsFailure)
                {
                    return Result<UserAccessDto>.Failure(targetResult.Error);
                }
                var target = targetResult.Value;
                if (isOwner && assignments.Count != 0)
                {
                    return Result<UserAccessDto>.Failure(
                        ApplicationErrors.Validation(
                            AccessFields.Assignments,
                            AccessMessages.OwnerAssignmentsForbidden,
                            AuditReasonCode.InvalidAssignment
                        )
                    );
                }

                var currentAccessResult = await ReadUserAccessAsync(userId, cancellationToken);
                if (currentAccessResult.IsFailure)
                {
                    return Result<UserAccessDto>.Failure(currentAccessResult.Error);
                }
                var currentAccess = currentAccessResult.Value;
                var before = new UserAccessAuditSnapshot(
                    currentAccess.IsGlobalOwner,
                    currentAccess.Assignments
                );

                if (target.IsActive && before.IsGlobalOwner && !isOwner)
                {
                    var ownerGuard = AccessPolicy.PreserveLastOwner(
                        target.IsActive,
                        before.IsGlobalOwner,
                        isOwner,
                        await CountActiveOwnersAsync(cancellationToken)
                    );
                    if (ownerGuard.IsFailure)
                    {
                        return Result<UserAccessDto>.Failure(ownerGuard.Error);
                    }
                }

                var memberships = await context
                    .UserPropertyScopes.Where(scope => scope.UserId == userId && scope.IsActive)
                    .ToListAsync(cancellationToken);
                var removedMemberships = memberships.Where(scope =>
                    assignments.All(item => item.PropertyId != scope.PropertyId)
                );

                foreach (var membership in removedMemberships)
                {
                    membership.SetActive(false, actorId, timeProvider.GetUtcNow());
                    await ReplaceGrantsAsync(
                        actorId,
                        userId,
                        membership.PropertyId,
                        [],
                        cancellationToken
                    );
                }

                foreach (var assignment in assignments)
                {
                    var assignmentResult = await ApplyAssignmentAsync(
                        actorId,
                        userId,
                        assignment,
                        actor,
                        cancellationToken
                    );
                    if (assignmentResult.IsFailure)
                    {
                        return Result<UserAccessDto>.Failure(assignmentResult.Error);
                    }
                }

                var ownerRole = await context.Roles.SingleAsync(
                    role => role.IsDefault && role.IsProtected && role.Name == Roles.Owner,
                    cancellationToken
                );
                var globalAssignments = await context
                    .UserRoles.Where(assignment => assignment.UserId == userId)
                    .ToListAsync(cancellationToken);

                foreach (var assignment in globalAssignments)
                {
                    assignment.IsActive = isOwner && assignment.RoleId == ownerRole.Id;
                }

                if (
                    isOwner
                    && globalAssignments.All(assignment => assignment.RoleId != ownerRole.Id)
                )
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

                if (target.IsActive && !isOwner)
                {
                    if (assignments.Count == 0)
                    {
                        return Result<UserAccessDto>.Failure(
                            ApplicationErrors.Validation(
                                AccessFields.Assignments,
                                AccessMessages.ReadableAssignmentRequired,
                                AuditReasonCode.InvalidAssignment
                            )
                        );
                    }
                }

                var changes = AccessAuditEvents.UserAccess(
                    before,
                    new UserAccessAuditSnapshot(isOwner, assignments)
                );
                // A write that changes nothing keeps the user signed in.
                if (Changed(changes))
                {
                    await InvalidateAsync(userId, actorId, cancellationToken);
                }
                await context.SaveChangesAsync(cancellationToken);

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.ReplaceUserAccess),
                    userId,
                    null,
                    changes
                );

                return await ReadUserAccessAsync(userId, cancellationToken);
            },
            cancellationToken
        );

    public Task<Result<PropertyAccess>> SetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        Guid version,
        Guid? roleId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken = default
    ) =>
        ChangeAsync(
            actorId,
            propertyId,
            AccessAuditDefinitions.For(AuditAction.ReplacePropertyAccess),
            userId,
            async actor =>
            {
                if (actorId == userId)
                {
                    return Result<PropertyAccess>.Failure(
                        AccessErrors.Forbidden(AuditReasonCode.SelfAssignment)
                    );
                }

                var shape = AccessInputRules.Capabilities(grants, AccessFields.ExtraCapabilities);
                if (shape.IsFailure)
                {
                    return Result<PropertyAccess>.Failure(shape.Error);
                }

                await context.LockAsync<ApplicationUser>(
                    [actorId, userId],
                    true,
                    cancellationToken
                );

                var targetResult = await GetTargetAsync(userId, version, cancellationToken);
                if (targetResult.IsFailure)
                {
                    return Result<PropertyAccess>.Failure(targetResult.Error);
                }
                var target = targetResult.Value;
                var existing = await context.UserPropertyScopes.SingleOrDefaultAsync(
                    scope => scope.UserId == userId && scope.PropertyId == propertyId,
                    cancellationToken
                );
                var isOwner = await HasGlobalPropertyAccessAsync(actorId, cancellationToken);

                if (!isOwner && existing is not { IsActive: true })
                {
                    return Result<PropertyAccess>.Failure(
                        AccessErrors.NotFound(ResourceNames.User, userId)
                    );
                }

                var targetIsOwner = await ProtectedOwnerResolver
                    .Assignments(context)
                    .AnyAsync(assignment => assignment.UserId == userId, cancellationToken);

                if (targetIsOwner)
                {
                    return Result<PropertyAccess>.Failure(
                        AccessErrors.Forbidden(AuditReasonCode.ProtectedOwner)
                    );
                }

                var previousGrants = await context
                    .UserPropertyGrants.Where(grant =>
                        grant.UserId == userId && grant.PropertyId == propertyId && grant.IsActive
                    )
                    .Select(grant => grant.CapabilityKey)
                    .ToArrayAsync(cancellationToken);
                var before = new MemberAccessAuditSnapshot(existing?.RoleId, previousGrants);

                if (roleId is { } id)
                {
                    var assignmentResult = await ApplyAssignmentAsync(
                        actorId,
                        userId,
                        new PropertyAccessAssignment(propertyId, id, grants),
                        actor,
                        cancellationToken
                    );
                    if (assignmentResult.IsFailure)
                    {
                        return Result<PropertyAccess>.Failure(assignmentResult.Error);
                    }
                }
                else
                {
                    if (grants.Count != 0)
                    {
                        return Result<PropertyAccess>.Failure(
                            ApplicationErrors.Validation(
                                AccessFields.ExtraCapabilities,
                                AccessMessages.RemovedMembershipGrants,
                                AuditReasonCode.InvalidAssignment
                            )
                        );
                    }

                    if (existing is null)
                    {
                        return Result<PropertyAccess>.Failure(
                            AccessErrors.NotFound(ResourceNames.User, userId)
                        );
                    }

                    existing.SetActive(false, actorId, timeProvider.GetUtcNow());
                    await ReplaceGrantsAsync(actorId, userId, propertyId, [], cancellationToken);
                }

                await context.SaveChangesAsync(cancellationToken);

                if (target.IsActive)
                {
                    var readable = await GetPropertyScopeAsync(
                        userId,
                        Capabilities.PropertyRead,
                        cancellationToken
                    );
                    if (readable.PropertyIds.Count == 0)
                    {
                        return Result<PropertyAccess>.Failure(
                            ApplicationErrors.Validation(
                                AccessFields.Assignments,
                                AccessMessages.ReadableAssignmentRequired,
                                AuditReasonCode.InvalidAssignment
                            )
                        );
                    }
                }

                var changes = AccessAuditEvents.MemberAccess(
                    before,
                    new MemberAccessAuditSnapshot(roleId, grants)
                );
                if (Changed(changes))
                {
                    await InvalidateAsync(userId, actorId, cancellationToken);
                }

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.ReplacePropertyAccess),
                    userId,
                    propertyId,
                    changes
                );

                if (roleId is null)
                {
                    return Result<PropertyAccess>.Success(
                        new PropertyAccess(
                            propertyId,
                            null,
                            null,
                            [],
                            [],
                            [],
                            target.AccessVersion,
                            false
                        )
                    );
                }

                return await ReadPropertyAccessAsync(userId, propertyId, false, cancellationToken);
            },
            cancellationToken
        );

    private async Task<Result<ApplicationUser>> GetTargetAsync(
        Guid userId,
        Guid version,
        CancellationToken cancellationToken
    )
    {
        var target = await context.Users.SingleOrDefaultAsync(
            user => user.Id == userId,
            cancellationToken
        );
        if (target is null)
        {
            return Result<ApplicationUser>.Failure(
                AccessErrors.NotFound(ResourceNames.User, userId)
            );
        }

        if (version != target.AccessVersion)
        {
            return Result<ApplicationUser>.Failure(
                AccessErrors.Concurrency(AccessMessages.UserAccessChanged)
            );
        }

        return Result<ApplicationUser>.Success(target);
    }

    private async Task<Result> ApplyAssignmentAsync(
        Guid actorId,
        Guid userId,
        PropertyAccessAssignment assignment,
        AuditActorSnapshot actor,
        CancellationToken cancellationToken
    )
    {
        var existing = await context.UserPropertyScopes.SingleOrDefaultAsync(
            scope => scope.UserId == userId && scope.PropertyId == assignment.PropertyId,
            cancellationToken
        );
        var property = await context
            .Properties.AsNoTracking()
            .SingleOrDefaultAsync(
                property => property.Id == assignment.PropertyId,
                cancellationToken
            );
        if (property is null)
        {
            return Result.Failure(
                AccessErrors.NotFound(ResourceNames.Property, assignment.PropertyId)
            );
        }

        if (existing is not { IsActive: true } && property.Status != PropertyStatus.Active)
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.PropertyId,
                    AccessMessages.AssignedPropertyActive,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        await context.LockAsync<ApplicationRole>([assignment.RoleId], false, cancellationToken);

        var role = await context.Roles.SingleOrDefaultAsync(
            role => role.Id == assignment.RoleId,
            cancellationToken
        );
        if (role is null)
        {
            return Result.Failure(AccessErrors.NotFound(ResourceNames.Role, assignment.RoleId));
        }
        if (!CanAssign(role, assignment.PropertyId))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.RoleId,
                    AccessMessages.AssignableRoleRequired,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }
        if (!assignment.ExtraCapabilities.All(CapabilityCatalog.IsKnown))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.ExtraCapabilities,
                    AccessMessages.EligibleGrantRequired,
                    AuditReasonCode.UnknownCapability
                )
            );
        }

        if (!assignment.ExtraCapabilities.All(CapabilityCatalog.IsPropertyEligible))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.ExtraCapabilities,
                    AccessMessages.EligibleGrantRequired,
                    AuditReasonCode.ProtectedOwner
                )
            );
        }

        var roleCapabilities = await RoleCapabilities(role.Id).ToArrayAsync(cancellationToken);
        if (!roleCapabilities.All(CapabilityCatalog.IsPropertyEligible))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.RoleId,
                    AccessMessages.OperationalOwnerCapabilities,
                    AuditReasonCode.ProtectedOwner
                )
            );
        }

        var effective = roleCapabilities
            .Union(assignment.ExtraCapabilities, StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        if (!effective.Contains(Capabilities.PropertyRead))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.RoleId,
                    AccessMessages.MembershipReadRequired,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        if (
            !await HasGlobalPropertyAccessAsync(actorId, cancellationToken)
            && effective.Any(capability => !actor.Capabilities.Contains(capability))
        )
        {
            return Result.Failure(AccessErrors.Forbidden(AuditReasonCode.GrantBeyondActor));
        }

        var now = timeProvider.GetUtcNow();

        if (existing is null)
        {
            existing = new UserPropertyScope(userId, assignment.PropertyId, role.Id, actorId, now);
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
            cancellationToken
        );
        return Result.Success();
    }

    private async Task ReplaceGrantsAsync(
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

    // Audit values are canonical, so an equal before and after means nothing changed.
    private static bool Changed(IEnumerable<AuditFieldChange> changes) =>
        changes.Any(change => change.Before != change.After);
}

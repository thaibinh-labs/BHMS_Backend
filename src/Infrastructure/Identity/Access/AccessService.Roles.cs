using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public Task<Result<RoleAccessDto>> CreatePropertyRoleAsync(
        Guid actorId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default
    )
    {
        var roleId = Guid.CreateVersion7();
        return ChangeAsync(
            actorId,
            propertyId,
            AccessAuditDefinitions.For(AuditAction.CreateRole),
            null,
            async actor =>
            {
                if (
                    !await context.Properties.AnyAsync(
                        property => property.Id == propertyId,
                        cancellationToken
                    )
                )
                {
                    return Result<RoleAccessDto>.Failure(
                        AccessErrors.NotFound(ResourceNames.Property, propertyId)
                    );
                }

                if (
                    string.IsNullOrWhiteSpace(name)
                    || name.Trim().Length > AccessLimits.RoleNameMaxLength
                )
                {
                    return Result<RoleAccessDto>.Failure(
                        ApplicationErrors.Validation(
                            AccessFields.Name,
                            AccessMessages.RoleNameRequired
                        )
                    );
                }
                var capabilityCheck = ValidateCapabilities(
                    capabilities,
                    actor,
                    propertyEligible: true
                );
                if (capabilityCheck.IsFailure)
                {
                    return Result<RoleAccessDto>.Failure(capabilityCheck.Error);
                }

                var role = new ApplicationRole
                {
                    Id = roleId,
                    Name = $"{propertyId:N}:{name.Trim()}",
                    DisplayName = name.Trim(),
                    PropertyId = propertyId,
                    IsActive = true,
                    IsDefault = false,
                    IsProtected = false,
                };
                var result = await roleManager.CreateAsync(role);

                var identityOutcome = RoleOutcomeTranslator.Translate(result);
                if (identityOutcome.IsFailure)
                {
                    return Result<RoleAccessDto>.Failure(identityOutcome.Error);
                }

                context.RolePermissions.AddRange(
                    capabilities.Select(key => new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionKey = key,
                        IsActive = true,
                    })
                );

                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.CreateRole),
                    role.Id,
                    propertyId,
                    AccessAuditEvents.RoleCreated(capabilities)
                );

                return Result<RoleAccessDto>.Success(
                    new RoleAccessDto(
                        role.Id,
                        role.DisplayName!,
                        propertyId,
                        true,
                        false,
                        role.AccessVersion,
                        capabilities.Order(StringComparer.Ordinal).ToArray()
                    )
                );
            },
            cancellationToken
        );
    }

    public Task<Result<RoleAccessDto>> UpdateScopedRoleAsync(
        Guid actorId,
        Guid? propertyId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken = default
    ) =>
        ChangeAsync(
            actorId,
            propertyId,
            AccessAuditDefinitions.For(AuditAction.SetRoleCapabilities),
            roleId,
            actor =>
                ApplyRoleUpdateAsync(
                    actorId,
                    roleId,
                    version,
                    capabilities,
                    isActive,
                    actor,
                    cancellationToken
                ),
            cancellationToken,
            async () =>
            {
                // Preserve endpoint visibility checks before the authoritative write-capability check.
                var roles = await GetRolesAsync(actorId, propertyId, cancellationToken);
                if (roles.IsFailure)
                {
                    return Result<AuditActorSnapshot>.Failure(roles.Error);
                }
                if (roles.Value.All(role => role.Id != roleId || role.PropertyId != propertyId))
                {
                    return Result<AuditActorSnapshot>.Failure(
                        AccessErrors.NotFound(ResourceNames.Role, roleId)
                    );
                }

                return await RequireManagementAsync(
                    actorId,
                    propertyId,
                    Capabilities.AccessRolesManage,
                    cancellationToken
                );
            }
        );

    private async Task<Result<RoleAccessDto>> ApplyRoleUpdateAsync(
        Guid actorId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        AuditActorSnapshot actor,
        CancellationToken cancellationToken
    )
    {
        var assignedUsers = await context
            .UserPropertyScopes.Where(scope => scope.RoleId == roleId && scope.IsActive)
            .Select(scope => scope.UserId)
            .ToArrayAsync(cancellationToken);

        var globalUsers = await context
            .UserRoles.Where(assignment => assignment.RoleId == roleId && assignment.IsActive)
            .Select(assignment => assignment.UserId)
            .ToArrayAsync(cancellationToken);

        await context.LockAsync<ApplicationUser>(
            assignedUsers.Concat(globalUsers).Append(actorId),
            true,
            cancellationToken
        );
        await context.LockAsync<ApplicationRole>([roleId], true, cancellationToken);

        var role = await context.Roles.SingleAsync(
            candidate => candidate.Id == roleId,
            cancellationToken
        );

        if (role.AccessVersion != version)
        {
            return Result<RoleAccessDto>.Failure(
                AccessErrors.Concurrency(AccessMessages.RoleChanged)
            );
        }

        if (role.PropertyId is null && !role.IsDefault)
        {
            return Result<RoleAccessDto>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.ProtectedOwner)
            );
        }

        var capabilityCheck = ValidateCapabilities(
            capabilities,
            actor,
            propertyEligible: !role.IsProtected
        );
        if (capabilityCheck.IsFailure)
        {
            return Result<RoleAccessDto>.Failure(capabilityCheck.Error);
        }

        if (role.IsProtected)
        {
            var ownerGuard = AccessPolicy.PreserveProtectedRole(isActive, capabilities);
            if (ownerGuard.IsFailure)
            {
                return Result<RoleAccessDto>.Failure(ownerGuard.Error);
            }
        }

        var before = new RoleAuditSnapshot(
            await RoleCapabilities(roleId).ToArrayAsync(cancellationToken),
            role.IsActive
        );
        var actorHasGlobalAccess = await HasGlobalPropertyAccessAsync(actorId, cancellationToken);

        if (!actorHasGlobalAccess && assignedUsers.Contains(actorId))
        {
            var ownResult = await GetPropertyAccessAsync(
                actorId,
                role.PropertyId!.Value,
                cancellationToken
            );
            if (ownResult.IsFailure)
            {
                return Result<RoleAccessDto>.Failure(ownResult.Error);
            }
            var own = ownResult.Value;
            var next = capabilities
                .Union(own.ExtraCapabilities, StringComparer.Ordinal)
                .ToHashSet(StringComparer.Ordinal);

            if (!isActive || !next.SetEquals(own.EffectiveCapabilities))
            {
                return Result<RoleAccessDto>.Failure(
                    AccessErrors.Forbidden(AuditReasonCode.SelfAssignment)
                );
            }
        }

        var mappings = await context
            .RolePermissions.Where(mapping => mapping.RoleId == roleId)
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
                IsActive = true,
            });

        context.RolePermissions.AddRange(newMappings);

        role.IsActive = isActive;
        role.AccessVersion = Guid.NewGuid();

        if (!isActive)
        {
            var memberships = await context
                .UserPropertyScopes.Where(scope => scope.RoleId == roleId && scope.IsActive)
                .ToListAsync(cancellationToken);

            foreach (var membership in memberships)
            {
                var previousGrants = await context
                    .UserPropertyGrants.Where(grant =>
                        grant.UserId == membership.UserId
                        && grant.PropertyId == membership.PropertyId
                        && grant.IsActive
                    )
                    .Select(grant => grant.CapabilityKey)
                    .ToArrayAsync(cancellationToken);
                // A membership removed with its role is a member access change, audited as one.
                Stage(
                    actor,
                    AccessAuditDefinitions.For(AuditAction.ReplacePropertyAccess),
                    membership.UserId,
                    membership.PropertyId,
                    AccessAuditEvents.MemberAccess(
                        new MemberAccessAuditSnapshot(membership.RoleId, previousGrants),
                        new MemberAccessAuditSnapshot(null, [])
                    )
                );
                membership.SetActive(false, actorId, timeProvider.GetUtcNow());
                await ReplaceGrantsAsync(
                    actorId,
                    membership.UserId,
                    membership.PropertyId,
                    [],
                    cancellationToken
                );
            }
        }

        await context.SaveChangesAsync(cancellationToken);

        foreach (var userId in assignedUsers.Concat(globalUsers).Distinct())
        {
            if (
                await context.Users.AnyAsync(
                    user => user.Id == userId && user.IsActive,
                    cancellationToken
                ) && !await HasGlobalPropertyAccessAsync(userId, cancellationToken)
            )
            {
                var scope = await GetPropertyScopeAsync(
                    userId,
                    Capabilities.PropertyRead,
                    cancellationToken
                );
                if (scope.PropertyIds.Count == 0)
                {
                    return Result<RoleAccessDto>.Failure(
                        ApplicationErrors.Validation(
                            AccessFields.Capabilities,
                            AccessMessages.RoleMembersReadable,
                            AuditReasonCode.InvalidAssignment
                        )
                    );
                }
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
                new RoleAuditSnapshot(capabilities, role.IsActive)
            )
        );

        return Result<RoleAccessDto>.Success(
            new RoleAccessDto(
                role.Id,
                role.DisplayName ?? role.Name!,
                role.PropertyId,
                role.IsActive,
                role.IsProtected,
                role.AccessVersion,
                capabilities.Order(StringComparer.Ordinal).ToArray()
            )
        );
    }

    private static Result ValidateCapabilities(
        IReadOnlyCollection<string> capabilities,
        AuditActorSnapshot actor,
        bool propertyEligible
    )
    {
        var shape = AccessInputRules.Capabilities(capabilities);
        if (shape.IsFailure)
        {
            return shape;
        }
        if (!capabilities.All(CapabilityCatalog.IsKnown))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.Capabilities,
                    AccessMessages.KnownCapabilityRequired,
                    AuditReasonCode.UnknownCapability
                )
            );
        }

        if (propertyEligible && !capabilities.All(CapabilityCatalog.IsPropertyEligible))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    AccessFields.Capabilities,
                    AccessMessages.OperationalOwnerCapabilities,
                    AuditReasonCode.ProtectedOwner
                )
            );
        }

        if (!capabilities.All(actor.Capabilities.Contains))
        {
            return Result.Failure(AccessErrors.Forbidden(AuditReasonCode.GrantBeyondActor));
        }

        return Result.Success();
    }

    public async Task<Result<IReadOnlyCollection<RoleAccessDto>>> GetRolesAsync(
        Guid actorId,
        Guid? propertyId,
        CancellationToken cancellationToken = default
    )
    {
        if (propertyId is { } id)
        {
            var actorResult = await GetPropertyAccessAsync(actorId, id, cancellationToken);
            if (actorResult.IsFailure)
            {
                return Result<IReadOnlyCollection<RoleAccessDto>>.Failure(actorResult.Error);
            }
            var actor = actorResult.Value;

            if (
                !actor.EffectiveCapabilities.Contains(Capabilities.AccessRolesManage)
                && !actor.EffectiveCapabilities.Contains(Capabilities.AccessUsersManage)
            )
            {
                return Result<IReadOnlyCollection<RoleAccessDto>>.Failure(AccessErrors.Forbidden());
            }
        }
        else
        {
            var management = await RequireManagementAsync(
                actorId,
                null,
                Capabilities.AccessRolesManage,
                cancellationToken
            );
            if (management.IsFailure)
            {
                return Result<IReadOnlyCollection<RoleAccessDto>>.Failure(management.Error);
            }
        }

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

        var roleDocuments = rows.Select(role => new RoleAccessDto(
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
        ));

        return Result<IReadOnlyCollection<RoleAccessDto>>.Success(roleDocuments.ToArray());
    }

    public async Task<Result<PagedResult<AccessUserSummaryDto>>> GetUsersAsync(
        Guid actorId,
        Guid? propertyId,
        string? search,
        int page,
        int pageSize,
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
            return Result<PagedResult<AccessUserSummaryDto>>.Failure(management.Error);
        }

        var pagination = new PageRequest(page, pageSize);
        var pagingValidation = await new PageRequestValidator<PageRequest>().ValidateAsync(
            pagination,
            cancellationToken
        );
        if (!pagingValidation.IsValid)
        {
            var errors = pagingValidation
                .Errors.GroupBy(failure =>
                    failure.PropertyName == nameof(PageRequest.PageSize)
                        ? AccessFields.PageSize
                        : AccessFields.Page
                )
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(failure => failure.ErrorMessage).ToArray()
                );
            return Result<PagedResult<AccessUserSummaryDto>>.Failure(
                ApplicationErrors.Validation(errors)
            );
        }
        if (search is { Length: > AccessLimits.SearchMaxLength })
        {
            return Result<PagedResult<AccessUserSummaryDto>>.Failure(
                ApplicationErrors.Validation(AccessFields.Search, AccessMessages.SearchTooLong)
            );
        }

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

        return await query
            .OrderBy(user => user.NormalizedUserName)
            .ThenBy(user => user.Id)
            .ToPagedResultAsync(
                pagination,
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
}

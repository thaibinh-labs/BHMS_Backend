using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>One role update, reached through the global route or a Property route.</summary>
public sealed class UpdateRoleCommandHandler(
    IUser user,
    IAccessStore store,
    IAccessReader reader,
    AccessMutationRunner mutations
)
    : IRequestHandler<UpdateRoleCommand, Result<RoleAccessDto>>,
        IRequestHandler<UpdatePropertyRoleCommand, Result<RoleAccessDto>>
{
    public Task<Result<RoleAccessDto>> Handle(
        UpdateRoleCommand request,
        CancellationToken cancellationToken
    ) =>
        UpdateAsync(
            null,
            request.RoleId,
            request.Version,
            request.Capabilities,
            request.IsActive,
            cancellationToken
        );

    public Task<Result<RoleAccessDto>> Handle(
        UpdatePropertyRoleCommand request,
        CancellationToken cancellationToken
    ) =>
        UpdateAsync(
            request.PropertyId,
            request.RoleId,
            request.Version,
            request.Capabilities,
            request.IsActive,
            cancellationToken
        );

    private Task<Result<RoleAccessDto>> UpdateAsync(
        Guid? propertyId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<RoleAccessDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }

        return mutations.RunAsync(
            actorId,
            propertyId,
            UpdateRoleCommand.Operation,
            roleId,
            actor => ApplyAsync(actorId, roleId, version, capabilities, isActive, actor),
            cancellationToken,
            async () =>
            {
                // A role outside this route's list is hidden, before the write check.
                var roles = await store.ListRolesAsync(propertyId, cancellationToken);
                if (roles.All(role => role.Id != roleId || role.PropertyId != propertyId))
                {
                    return Result<AuditActorSnapshot>.Failure(
                        AccessErrors.NotFound(ResourceNames.Role, roleId)
                    );
                }
                return await mutations.RequireManagementAsync(
                    actorId,
                    propertyId,
                    Capabilities.AccessRolesManage,
                    cancellationToken
                );
            }
        );

        async Task<Result<RoleAccessDto>> ApplyAsync(
            Guid actorId,
            Guid roleId,
            Guid version,
            IReadOnlyCollection<string> capabilities,
            bool isActive,
            AuditActorSnapshot actor
        )
        {
            var memberships = await store.GetActiveRoleMembershipsAsync(roleId, cancellationToken);
            var assignedUsers = memberships.Select(membership => membership.UserId).ToArray();
            var globalUsers = await store.GetActiveGlobalRoleUsersAsync(roleId, cancellationToken);
            await store.LockUsersAsync(
                assignedUsers.Concat(globalUsers).Append(actorId),
                cancellationToken
            );
            await store.LockRolesAsync([roleId], true, cancellationToken);

            var role = (await store.GetRoleAsync(roleId, null, cancellationToken))!;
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
            var capabilityCheck = AccessAssignments.ValidateRoleCapabilities(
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
                await store.GetRoleCapabilitiesAsync(roleId, cancellationToken),
                role.IsActive
            );
            if (
                !await reader.HasGlobalPropertyAccessAsync(actorId, cancellationToken)
                && assignedUsers.Contains(actorId)
            )
            {
                // A member may not change the access the role gives themself.
                var own = await reader.GetPropertyAccessAsync(
                    actorId,
                    role.PropertyId!.Value,
                    cancellationToken
                );
                if (own.IsFailure)
                {
                    return Result<RoleAccessDto>.Failure(own.Error);
                }
                var next = capabilities
                    .Union(own.Value.ExtraCapabilities, StringComparer.Ordinal)
                    .ToHashSet(StringComparer.Ordinal);
                if (!isActive || !next.SetEquals(own.Value.EffectiveCapabilities))
                {
                    return Result<RoleAccessDto>.Failure(
                        AccessErrors.Forbidden(AuditReasonCode.SelfAssignment)
                    );
                }
            }

            var newVersion = await store.UpdateRoleAsync(
                roleId,
                capabilities,
                isActive,
                cancellationToken
            );
            if (!isActive)
            {
                foreach (var membership in memberships)
                {
                    var previousGrants = await store.GetActiveGrantsAsync(
                        membership.UserId,
                        membership.PropertyId,
                        cancellationToken
                    );
                    // A membership removed with its role is a member access change, audited as one.
                    mutations.StageSucceeded(
                        actor,
                        ReplaceMemberAccessCommand.Operation,
                        membership.UserId,
                        membership.PropertyId,
                        AccessAuditEvents.MemberAccess(
                            new MemberAccessAuditSnapshot(membership.RoleId, previousGrants),
                            new MemberAccessAuditSnapshot(null, [])
                        )
                    );
                    await store.EndMembershipAsync(
                        actorId,
                        membership.UserId,
                        membership.PropertyId,
                        cancellationToken
                    );
                }
            }
            await store.SaveChangesAsync(cancellationToken);

            foreach (var userId in assignedUsers.Concat(globalUsers).Distinct())
            {
                if (
                    await store.GetUserAsync(userId, cancellationToken) is { IsActive: true }
                    && !await reader.HasGlobalPropertyAccessAsync(userId, cancellationToken)
                )
                {
                    var scope = await reader.GetPropertyScopeAsync(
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
                await store.InvalidateAsync(userId, actorId, cancellationToken);
            }
            mutations.StageSucceeded(
                actor,
                UpdateRoleCommand.Operation,
                roleId,
                role.PropertyId,
                AccessAuditEvents.RoleChanged(before, new RoleAuditSnapshot(capabilities, isActive))
            );

            return Result<RoleAccessDto>.Success(
                new RoleAccessDto(
                    role.Id,
                    role.Name,
                    role.PropertyId,
                    isActive,
                    role.IsProtected,
                    newVersion,
                    capabilities.Order(StringComparer.Ordinal).ToArray()
                )
            );
        }
    }
}

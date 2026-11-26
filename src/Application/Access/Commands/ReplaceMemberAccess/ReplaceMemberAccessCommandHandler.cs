using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed class ReplaceMemberAccessCommandHandler(
    IUser user,
    IAccessStore store,
    IAccessReader reader,
    IUserAccountStore accounts,
    AccessAssignments assignments,
    AccessMutationRunner mutations
) : IRequestHandler<ReplaceMemberAccessCommand, Result<MemberAccessDto>>
{
    public async Task<Result<MemberAccessDto>> Handle(
        ReplaceMemberAccessCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Result<MemberAccessDto>.Failure(ApplicationErrors.Unauthenticated());
        }

        var result = await mutations.RunAsync(
            actorId,
            request.PropertyId,
            ReplaceMemberAccessCommand.Operation,
            request.UserId,
            actor => ReplaceAsync(actorId, request, actor, cancellationToken),
            cancellationToken
        );
        return result.IsFailure
            ? Result<MemberAccessDto>.Failure(result.Error)
            : await MemberAccessDocuments.ToDtoAsync(
                result.Value,
                request.UserId,
                accounts,
                cancellationToken
            );
    }

    private async Task<Result<PropertyAccess>> ReplaceAsync(
        Guid actorId,
        ReplaceMemberAccessCommand request,
        AuditActorSnapshot actor,
        CancellationToken cancellationToken
    )
    {
        var (propertyId, userId, roleId, grants) = (
            request.PropertyId,
            request.UserId,
            request.RoleId,
            request.ExtraCapabilities
        );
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
        await store.LockUsersAsync([actorId, userId], cancellationToken);

        var target = await store.GetUserAsync(userId, cancellationToken);
        if (target is null)
        {
            return Result<PropertyAccess>.Failure(
                AccessErrors.NotFound(ResourceNames.User, userId)
            );
        }
        if (target.AccessVersion != request.AccessVersion)
        {
            return Result<PropertyAccess>.Failure(
                AccessErrors.Concurrency(AccessMessages.UserAccessChanged)
            );
        }
        var existing = await store.GetMembershipAsync(userId, propertyId, cancellationToken);
        if (
            !await reader.HasGlobalPropertyAccessAsync(actorId, cancellationToken)
            && existing is not { IsActive: true }
        )
        {
            return Result<PropertyAccess>.Failure(
                AccessErrors.NotFound(ResourceNames.User, userId)
            );
        }
        if (await reader.HasProtectedOwnerAssignmentAsync(userId, cancellationToken))
        {
            return Result<PropertyAccess>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.ProtectedOwner)
            );
        }

        var before = new MemberAccessAuditSnapshot(
            existing?.RoleId,
            await store.GetActiveGrantsAsync(userId, propertyId, cancellationToken)
        );
        if (roleId is { } id)
        {
            var applied = await assignments.ApplyAsync(
                actorId,
                userId,
                new PropertyAccessAssignment(propertyId, id, grants),
                actor,
                cancellationToken
            );
            if (applied.IsFailure)
            {
                return Result<PropertyAccess>.Failure(applied.Error);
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
            await store.EndMembershipAsync(actorId, userId, propertyId, cancellationToken);
        }
        await store.SaveChangesAsync(cancellationToken);

        if (target.IsActive)
        {
            var readable = await reader.GetPropertyScopeAsync(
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
        if (AccessMutationRunner.HasChanges(changes))
        {
            await store.InvalidateAsync(userId, actorId, cancellationToken);
        }
        mutations.StageSucceeded(
            actor,
            ReplaceMemberAccessCommand.Operation,
            userId,
            propertyId,
            changes
        );

        return roleId is null
            ? Result<PropertyAccess>.Success(
                new PropertyAccess(
                    propertyId,
                    null,
                    null,
                    [],
                    [],
                    [],
                    await reader.GetAccessVersionAsync(userId, cancellationToken),
                    false
                )
            )
            : await store.GetMemberAccessAsync(userId, propertyId, cancellationToken);
    }
}

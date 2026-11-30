using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Application.Access;

public sealed class ReplaceUserAccessCommandHandler(
    IAccessStore store,
    IUserAccountStore accounts,
    IAccessReader reader,
    AccessAssignments assignments,
    IAuditScope audit,
    ICurrentAccess currentAccess
) : IRequestHandler<ReplaceUserAccessCommand, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        ReplaceUserAccessCommand request,
        CancellationToken cancellationToken
    )
    {
        var userId = request.UserId;
        var isOwner = request.IsGlobalOwner;
        var requested = request.Assignments;

        if (currentAccess.UserId == userId)
        {
            return Result<UserAccountDto>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.SelfAssignment)
            );
        }
        var shape = AccessInputRules.Assignments(requested);
        if (shape.IsFailure)
        {
            return Result<UserAccountDto>.Failure(shape.Error);
        }
        await store.LockUsersAsync([userId], cancellationToken);

        var target = await store.GetUserAsync(userId, cancellationToken);
        if (target is null)
        {
            return Result<UserAccountDto>.Failure(
                AccessErrors.NotFound(ResourceNames.User, userId)
            );
        }
        if (target.AccessVersion != request.AccessVersion)
        {
            return Result<UserAccountDto>.Failure(
                AccessErrors.Concurrency(AccessMessages.UserAccessChanged)
            );
        }
        if (isOwner && requested.Count != 0)
        {
            return Result<UserAccountDto>.Failure(
                ApplicationErrors.Validation(
                    AccessFields.Assignments,
                    AccessMessages.OwnerAssignmentsForbidden,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        var current = await store.GetUserAccessAsync(userId, cancellationToken);
        if (current is null)
        {
            return Result<UserAccountDto>.Failure(
                AccessErrors.NotFound(ResourceNames.User, userId)
            );
        }
        var previousAssignments = current.Assignments.ToArray();
        if (target.IsActive && current.IsGlobalOwner && !isOwner)
        {
            var ownerGuard = AccessPolicy.PreserveLastOwner(
                target.IsActive,
                current.IsGlobalOwner,
                isOwner,
                await reader.CountActiveOwnersAsync(cancellationToken)
            );
            if (ownerGuard.IsFailure)
            {
                return Result<UserAccountDto>.Failure(ownerGuard.Error);
            }
        }

        foreach (var membership in await store.GetActiveMembershipsAsync(userId, cancellationToken))
        {
            if (requested.All(item => item.PropertyId != membership.PropertyId))
            {
                await store.EndMembershipAsync(
                    currentAccess.UserId,
                    userId,
                    membership.PropertyId,
                    cancellationToken
                );
            }
        }
        foreach (var assignment in requested)
        {
            var applied = await assignments.ApplyAsync(
                currentAccess.UserId,
                userId,
                assignment,
                cancellationToken
            );
            if (applied.IsFailure)
            {
                return Result<UserAccountDto>.Failure(applied.Error);
            }
        }
        await store.SetGlobalOwnerAsync(userId, isOwner, cancellationToken);

        if (target.IsActive && !isOwner && requested.Count == 0)
        {
            return Result<UserAccountDto>.Failure(
                ApplicationErrors.Validation(
                    AccessFields.Assignments,
                    AccessMessages.ReadableAssignmentRequired,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        AuditFieldChange[] changes =
        [
            AccessAuditDefinitions.IsGlobalOwner.Change(current.IsGlobalOwner, isOwner),
            AccessAuditDefinitions.Assignments.Change(previousAssignments, requested),
        ];
        // Audit values are canonical, so an equal before and after means nothing changed; a write
        // that changes nothing keeps the user signed in.
        if (changes.Any(change => change.Before != change.After))
        {
            await store.InvalidateAsync(userId, currentAccess.UserId, cancellationToken);
        }
        await store.SaveChangesAsync(cancellationToken);
        audit.Change(changes);

        return await UserAccountDocuments.ReadAsync(accounts, store, userId, cancellationToken);
    }
}

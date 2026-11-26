using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed class ReplaceUserAccessCommandHandler(
    IAccessStore store,
    IAccessReader reader,
    AccessAssignments assignments,
    IAuditService auditService,
    ICurrentAccess currentAccess
) : IRequestHandler<ReplaceUserAccessCommand, Result<UserAccessDto>>
{
    public async Task<Result<UserAccessDto>> Handle(
        ReplaceUserAccessCommand request,
        CancellationToken cancellationToken
    )
    {
        var userId = request.UserId;
        var isOwner = request.IsGlobalOwner;
        var requested = request.Assignments;

        if (currentAccess.UserId == userId)
        {
            return Result<UserAccessDto>.Failure(
                AccessErrors.Forbidden(AuditReasonCode.SelfAssignment)
            );
        }
        var shape = AccessInputRules.Assignments(requested);
        if (shape.IsFailure)
        {
            return Result<UserAccessDto>.Failure(shape.Error);
        }
        await store.LockUsersAsync([userId], cancellationToken);

        var target = await store.GetUserAsync(userId, cancellationToken);
        if (target is null)
        {
            return Result<UserAccessDto>.Failure(AccessErrors.NotFound(ResourceNames.User, userId));
        }
        if (target.AccessVersion != request.AccessVersion)
        {
            return Result<UserAccessDto>.Failure(
                AccessErrors.Concurrency(AccessMessages.UserAccessChanged)
            );
        }
        if (isOwner && requested.Count != 0)
        {
            return Result<UserAccessDto>.Failure(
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
            return Result<UserAccessDto>.Failure(AccessErrors.NotFound(ResourceNames.User, userId));
        }
        var before = new UserAccessAuditSnapshot(current.IsGlobalOwner, current.Assignments);
        if (target.IsActive && before.IsGlobalOwner && !isOwner)
        {
            var ownerGuard = AccessPolicy.PreserveLastOwner(
                target.IsActive,
                before.IsGlobalOwner,
                isOwner,
                await reader.CountActiveOwnersAsync(cancellationToken)
            );
            if (ownerGuard.IsFailure)
            {
                return Result<UserAccessDto>.Failure(ownerGuard.Error);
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
                return Result<UserAccessDto>.Failure(applied.Error);
            }
        }
        await store.SetGlobalOwnerAsync(userId, isOwner, cancellationToken);

        if (target.IsActive && !isOwner && requested.Count == 0)
        {
            return Result<UserAccessDto>.Failure(
                ApplicationErrors.Validation(
                    AccessFields.Assignments,
                    AccessMessages.ReadableAssignmentRequired,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        var changes = AccessAuditEvents.UserAccess(
            before,
            new UserAccessAuditSnapshot(isOwner, requested)
        );
        // A write that changes nothing keeps the user signed in.
        if (AccessAuditEvents.HasChanges(changes))
        {
            await store.InvalidateAsync(userId, currentAccess.UserId, cancellationToken);
        }
        await store.SaveChangesAsync(cancellationToken);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                ReplaceUserAccessCommand.Operation,
                currentAccess.AuditActor,
                userId,
                null,
                changes
            )
        );

        return Result<UserAccessDto>.Success(
            (await store.GetUserAccessAsync(userId, cancellationToken))!
        );
    }
}

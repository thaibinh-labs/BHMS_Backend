using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public sealed class ReplaceUserAccessCommandHandler(
    IUser user,
    IAccessStore store,
    IAccessReader reader,
    AccessAssignments assignments,
    AccessMutationRunner mutations
) : IRequestHandler<ReplaceUserAccessCommand, Result<UserAccessDto>>
{
    public Task<Result<UserAccessDto>> Handle(
        ReplaceUserAccessCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<UserAccessDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var userId = request.UserId;
        var isOwner = request.IsGlobalOwner;
        var requested = request.Assignments;

        return mutations.RunAsync(
            actorId,
            null,
            ReplaceUserAccessCommand.Operation,
            userId,
            async actor =>
            {
                if (actorId == userId)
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
                await store.LockUsersAsync([actorId, userId], cancellationToken);

                var target = await store.GetUserAsync(userId, cancellationToken);
                if (target is null)
                {
                    return Result<UserAccessDto>.Failure(
                        AccessErrors.NotFound(ResourceNames.User, userId)
                    );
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
                    return Result<UserAccessDto>.Failure(
                        AccessErrors.NotFound(ResourceNames.User, userId)
                    );
                }
                var before = new UserAccessAuditSnapshot(
                    current.IsGlobalOwner,
                    current.Assignments
                );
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

                foreach (
                    var membership in await store.GetActiveMembershipsAsync(
                        userId,
                        cancellationToken
                    )
                )
                {
                    if (requested.All(item => item.PropertyId != membership.PropertyId))
                    {
                        await store.EndMembershipAsync(
                            actorId,
                            userId,
                            membership.PropertyId,
                            cancellationToken
                        );
                    }
                }
                foreach (var assignment in requested)
                {
                    var applied = await assignments.ApplyAsync(
                        actorId,
                        userId,
                        assignment,
                        actor,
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
                if (AccessMutationRunner.HasChanges(changes))
                {
                    await store.InvalidateAsync(userId, actorId, cancellationToken);
                }
                await store.SaveChangesAsync(cancellationToken);
                mutations.StageSucceeded(
                    actor,
                    ReplaceUserAccessCommand.Operation,
                    userId,
                    null,
                    changes
                );

                return Result<UserAccessDto>.Success(
                    (await store.GetUserAccessAsync(userId, cancellationToken))!
                );
            },
            cancellationToken
        );
    }
}

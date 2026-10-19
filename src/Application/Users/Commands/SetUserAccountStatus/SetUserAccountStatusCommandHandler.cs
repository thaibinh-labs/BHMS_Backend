using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class SetUserAccountStatusCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations
) : IRequestHandler<SetUserAccountStatusCommand, Result<UserAccountDto>>
{
    public Task<Result<UserAccountDto>> Handle(
        SetUserAccountStatusCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<UserAccountDto>.Failure(UserAccountErrors.Unauthenticated())
            );
        }

        return mutations.RunAsync(
            actorId,
            request.UserId,
            request.AuditOperation,
            false,
            async actor =>
            {
                var otherAccount = UserAccountPolicy.RequireOtherAccount(actorId, request.UserId);
                if (otherAccount.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(otherAccount.Error);
                }

                var targetResult = await UserAccountDocuments.TargetAsync(
                    store,
                    request.UserId,
                    request.AccessVersion,
                    cancellationToken
                );
                if (targetResult.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(targetResult.Error);
                }

                var target = targetResult.Value;
                if (target.IsActive == request.IsActive)
                {
                    return await UserAccountDocuments.ReadAsync(
                        store,
                        access,
                        actorId,
                        target.Id,
                        cancellationToken
                    );
                }

                var isOwner = await access.HasProtectedOwnerAssignmentAsync(
                    target.Id,
                    cancellationToken
                );
                if (
                    !request.IsActive
                    && isOwner
                    && await access.CountActiveOwnersAsync(cancellationToken) <= 1
                )
                {
                    return Result<UserAccountDto>.Failure(
                        UserAccountErrors.Lifecycle(
                            UserAccountPolicy.LastActiveOwnerError,
                            AuditReasonCode.LastActiveOwner
                        )
                    );
                }

                if (
                    request.IsActive
                    && !isOwner
                    && !await access.HasReadableMembershipAsync(target.Id, cancellationToken)
                )
                {
                    return Result<UserAccountDto>.Failure(
                        UserAccountErrors.Lifecycle(
                            "Staff reactivation requires a valid readable Property assignment.",
                            AuditReasonCode.InvalidAssignment
                        )
                    );
                }

                var updated = UserAccountDocuments.Touch(target, actorId, clock) with
                {
                    IsActive = request.IsActive,
                };
                var update = await store.UpdateAsync(
                    updated,
                    request.AccessVersion,
                    cancellationToken
                );
                if (update.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(update.Error);
                }

                var invalidation = await identity.InvalidateSessionsAsync(
                    target.Id,
                    cancellationToken
                );
                if (invalidation.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(invalidation.Error);
                }

                audit.StageSucceeded(
                    UserAuditEvents.Succeeded(
                        actor,
                        request.AuditOperation,
                        target.Id,
                        request.Reason.Trim(),
                        UserAuditEvents.StatusChanged(target.IsActive, request.IsActive)
                    )
                );
                return await UserAccountDocuments.ReadAsync(
                    store,
                    access,
                    actorId,
                    target.Id,
                    cancellationToken
                );
            },
            cancellationToken
        );
    }
}

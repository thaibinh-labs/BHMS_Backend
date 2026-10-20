using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class ResetUserPasswordCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations
) : IRequestHandler<ResetUserPasswordCommand, Result<UserAccountDto>>
{
    public Task<Result<UserAccountDto>> Handle(
        ResetUserPasswordCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<UserAccountDto>.Failure(ApplicationErrors.Unauthenticated())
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
                var updated = UserAccountDocuments.Touch(target, actorId, clock);

                var revisionUpdate = await store.UpdateAsync(
                    updated,
                    request.AccessVersion,
                    cancellationToken
                );
                if (revisionUpdate.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(revisionUpdate.Error);
                }

                var passwordReset = await identity.ResetPasswordAsync(
                    target.Id,
                    request.NewPassword,
                    cancellationToken
                );
                if (passwordReset.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(passwordReset.Error);
                }

                audit.StageSucceeded(
                    UserAuditEvents.Succeeded(
                        actor,
                        request.AuditOperation,
                        target.Id,
                        request.Reason.Trim(),
                        []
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

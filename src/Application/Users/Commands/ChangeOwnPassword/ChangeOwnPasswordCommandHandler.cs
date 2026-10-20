using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class ChangeOwnPasswordCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations
) : IRequestHandler<ChangeOwnPasswordCommand, Result>
{
    public async Task<Result> Handle(
        ChangeOwnPasswordCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Result.Failure(ApplicationErrors.Unauthenticated());
        }

        var operation = UserAuditDefinitions.For(AuditAction.ChangeUserPassword);
        return await mutations.RunAsync(
            actorId,
            actorId,
            operation,
            true,
            async actor =>
            {
                var targetResult = await UserAccountDocuments.TargetAsync(
                    store,
                    actorId,
                    request.AccessVersion,
                    cancellationToken
                );
                if (targetResult.IsFailure)
                {
                    return Result.Failure(targetResult.Error);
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
                    return Result.Failure(revisionUpdate.Error);
                }

                var passwordChange = await identity.ChangePasswordAsync(
                    actorId,
                    request.CurrentPassword,
                    request.NewPassword,
                    cancellationToken
                );
                if (passwordChange.IsFailure)
                {
                    return Result.Failure(passwordChange.Error);
                }

                audit.StageSucceeded(
                    UserAuditEvents.Succeeded(actor, operation, actorId, null, [])
                );

                return Result.Success();
            },
            cancellationToken
        );
    }
}

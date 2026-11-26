using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class ResetUserPasswordCommandHandler(
    IIdentityService identity,
    IUserAccountStore store,
    IAccessStore accessStore,
    IAuditService audit,
    TimeProvider clock,
    ICurrentAccess currentAccess
) : IRequestHandler<ResetUserPasswordCommand, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        ResetUserPasswordCommand request,
        CancellationToken cancellationToken
    )
    {
        var otherAccount = UserAccountPolicy.RequireOtherAccount(
            currentAccess.UserId,
            request.UserId
        );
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
        var updated = UserAccountDocuments.Touch(target, currentAccess.UserId, clock);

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
                currentAccess.AuditActor,
                request.AuditOperation,
                target.Id,
                request.Reason.Trim(),
                []
            )
        );

        return await UserAccountDocuments.ReadAsync(
            store,
            accessStore,
            target.Id,
            cancellationToken
        );
    }
}

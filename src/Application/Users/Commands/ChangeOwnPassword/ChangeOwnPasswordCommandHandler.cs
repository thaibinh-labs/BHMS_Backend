using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class ChangeOwnPasswordCommandHandler(
    IIdentityService identity,
    IUserAccountStore store,
    IAuditService audit,
    TimeProvider clock,
    ICurrentAccess currentAccess
) : IRequestHandler<ChangeOwnPasswordCommand, Result>
{
    public async Task<Result> Handle(
        ChangeOwnPasswordCommand request,
        CancellationToken cancellationToken
    )
    {
        // A deactivated account keeps its session until it expires; it may not change anything.
        if (await store.GetAsync(currentAccess.UserId, cancellationToken) is not { IsActive: true })
        {
            return Result.Failure(ApplicationErrors.Unauthenticated());
        }

        var targetResult = await UserAccountDocuments.TargetAsync(
            store,
            currentAccess.UserId,
            request.AccessVersion,
            cancellationToken
        );
        if (targetResult.IsFailure)
        {
            return Result.Failure(targetResult.Error);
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
            return Result.Failure(revisionUpdate.Error);
        }

        var passwordChange = await identity.ChangePasswordAsync(
            currentAccess.UserId,
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken
        );
        if (passwordChange.IsFailure)
        {
            return Result.Failure(passwordChange.Error);
        }

        audit.StageSucceeded(
            UserAuditEvents.Succeeded(
                currentAccess.AuditActor,
                request.AuditOperation,
                currentAccess.UserId,
                null,
                []
            )
        );

        return Result.Success();
    }
}

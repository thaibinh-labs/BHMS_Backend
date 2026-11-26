using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class UpdateUserAccountCommandHandler(
    IUserAccountStore store,
    IAccessStore accessStore,
    IAuditService audit,
    TimeProvider clock,
    ICurrentAccess currentAccess
) : IRequestHandler<UpdateUserAccountCommand, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        UpdateUserAccountCommand request,
        CancellationToken cancellationToken
    )
    {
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
        var updated = UserAccountDocuments.Touch(target, currentAccess.UserId, clock) with
        {
            DisplayName = request.DisplayName.Trim(),
        };

        var profileUpdate = await store.UpdateAsync(
            updated,
            request.AccessVersion,
            cancellationToken
        );
        if (profileUpdate.IsFailure)
        {
            return Result<UserAccountDto>.Failure(profileUpdate.Error);
        }

        // Audit the field without copying its personal values.
        audit.StageSucceeded(
            UserAuditEvents.Succeeded(
                currentAccess.AuditActor,
                request.AuditOperation,
                target.Id,
                request.Reason.Trim(),
                UserAuditEvents.ProfileChanged()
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

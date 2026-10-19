using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class UpdateUserAccountCommandHandler(
    IUser user,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations
) : IRequestHandler<UpdateUserAccountCommand, Result<UserAccountDto>>
{
    public Task<Result<UserAccountDto>> Handle(
        UpdateUserAccountCommand request,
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
                var updated = UserAccountDocuments.Touch(target, actorId, clock) with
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
                        actor,
                        request.AuditOperation,
                        target.Id,
                        request.Reason.Trim(),
                        UserAuditEvents.ProfileChanged()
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

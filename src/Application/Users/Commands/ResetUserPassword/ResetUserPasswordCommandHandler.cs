using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class ResetUserPasswordCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations) : IRequestHandler<ResetUserPasswordCommand, UserAccountDocument>
{
    public Task<UserAccountDocument> Handle(ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        var actorId = user.Id ?? throw new UnauthorizedAccessException();

        return mutations.RunAsync(
            actorId,
            request.UserId,
            request.AuditOperation,
            false,
            async actor =>
            {
                UserAccountPolicy.RequireOtherAccount(actorId, request.UserId);

                var target = await UserAccountDocuments.TargetAsync(
                    store,
                    request.UserId,
                    request.AccessVersion,
                    cancellationToken);
                var updated = UserAccountDocuments.Touch(target, actorId, clock);

                await store.UpdateAsync(updated, request.AccessVersion, cancellationToken);
                await identity.ResetPasswordAsync(target.Id, request.NewPassword, cancellationToken);

                audit.StageSucceeded(UserAuditEvents.Succeeded(
                    actor,
                    request.AuditOperation,
                    target.Id,
                    request.Reason.Trim(),
                    []));

                return await UserAccountDocuments.ReadAsync(
                    store,
                    access,
                    actorId,
                    target.Id,
                    cancellationToken);
            },
            cancellationToken);
    }
}

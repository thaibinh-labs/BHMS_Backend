using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class ChangeOwnPasswordCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations) : IRequestHandler<ChangeOwnPasswordCommand>
{
    public async Task Handle(ChangeOwnPasswordCommand request, CancellationToken cancellationToken)
    {
        var actorId = user.Id ?? throw new UnauthorizedAccessException();
        var operation = UserAuditDefinitions.For(AuditAction.ChangeUserPassword);
        await mutations.RunAsync(
            actorId,
            actorId,
            operation,
            true,
            async actor =>
            {
                var target = await UserAccountDocuments.TargetAsync(
                    store,
                    actorId,
                    request.AccessVersion,
                    cancellationToken);
                var updated = UserAccountDocuments.Touch(target, actorId, clock);

                await store.UpdateAsync(updated, request.AccessVersion, cancellationToken);
                await identity.ChangePasswordAsync(
                    actorId,
                    request.CurrentPassword,
                    request.NewPassword,
                    cancellationToken);

                audit.StageSucceeded(UserAuditEvents.Succeeded(
                    actor,
                    operation,
                    actorId,
                    null,
                    []));

                return true;
            },
            cancellationToken);
    }
}

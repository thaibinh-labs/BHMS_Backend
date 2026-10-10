using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Application.Users;

public sealed class UpdateUserAccountCommandHandler(
    IUser user,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations) : IRequestHandler<UpdateUserAccountCommand, UserAccountDocument>
{
    public Task<UserAccountDocument> Handle(UpdateUserAccountCommand request, CancellationToken cancellationToken)
    {
        var actorId = user.Id ?? throw new UnauthorizedAccessException();
        return mutations.RunAsync(actorId, request.UserId, AuditAction.UpdateUserProfile, false, async actor =>
        {
            var target = await UserAccountDocuments.TargetAsync(
                store, request.UserId, request.AccessVersion, cancellationToken);
            var updated = UserAccountDocuments.Touch(target, actorId, clock) with
            {
                DisplayName = request.DisplayName.Trim()
            };

            await store.UpdateAsync(updated, request.AccessVersion, cancellationToken);

            // Audit the field without copying its personal values.
            UserAccountDocuments.StageAudit(audit, actor, AuditAction.UpdateUserProfile, target.Id,
                request.Reason.Trim(), [new("DisplayName", null, "Changed")]);

            return await UserAccountDocuments.ReadAsync(store, access, actorId, target.Id, cancellationToken);
        }, cancellationToken);
    }
}

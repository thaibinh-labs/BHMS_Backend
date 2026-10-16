using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class SetUserAccountStatusCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations) : IRequestHandler<SetUserAccountStatusCommand, UserAccountDocument>
{
    public Task<UserAccountDocument> Handle(SetUserAccountStatusCommand request, CancellationToken cancellationToken)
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

                if (target.IsActive == request.IsActive)
                {
                    return await UserAccountDocuments.ReadAsync(
                        store,
                        access,
                        actorId,
                        target.Id,
                        cancellationToken);
                }

                var isOwner = await access.HasProtectedOwnerAssignmentAsync(target.Id, cancellationToken);

                if (!request.IsActive && isOwner && await access.CountActiveOwnersAsync(cancellationToken) <= 1)
                {
                    throw new UserAccountRejection(
                        new ConflictException(ConflictKind.Lifecycle, UserAccountPolicy.LastActiveOwnerError),
                        AuditReasonCode.LastActiveOwner);
                }

                if (request.IsActive && !isOwner
                    && !await access.HasReadableMembershipAsync(target.Id, cancellationToken))
                {
                    throw new UserAccountRejection(
                        new ConflictException(
                            ConflictKind.Lifecycle,
                            "Staff reactivation requires a valid readable Property assignment."),
                        AuditReasonCode.InvalidAssignment);
                }

                var updated = UserAccountDocuments.Touch(target, actorId, clock) with { IsActive = request.IsActive };

                await store.UpdateAsync(updated, request.AccessVersion, cancellationToken);
                await identity.InvalidateSessionsAsync(target.Id, cancellationToken);

                audit.StageSucceeded(UserAuditEvents.Succeeded(
                    actor,
                    request.AuditOperation,
                    target.Id,
                    request.Reason.Trim(),
                    UserAuditEvents.StatusChanged(target.IsActive, request.IsActive)));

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

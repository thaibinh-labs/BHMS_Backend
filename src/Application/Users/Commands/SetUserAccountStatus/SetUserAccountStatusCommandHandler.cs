using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed class SetUserAccountStatusCommandHandler(
    IIdentityService identity,
    IUserAccountStore store,
    IAccessStore accessStore,
    IAccessReader access,
    IAuditScope audit,
    TimeProvider clock,
    ICurrentAccess currentAccess
) : IRequestHandler<SetUserAccountStatusCommand, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        SetUserAccountStatusCommand request,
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
        if (target.IsActive == request.IsActive)
        {
            // Already in the requested state: no second effect and no second audit.
            audit.Skip();
            return await UserAccountDocuments.ReadAsync(
                store,
                accessStore,
                target.Id,
                cancellationToken
            );
        }

        var isOwner = await access.HasProtectedOwnerAssignmentAsync(target.Id, cancellationToken);
        if (
            !request.IsActive
            && isOwner
            && await access.CountActiveOwnersAsync(cancellationToken) <= 1
        )
        {
            return Result<UserAccountDto>.Failure(UserAccountErrors.LastActiveOwner());
        }

        if (
            request.IsActive
            && !isOwner
            && !await access.HasReadableMembershipAsync(target.Id, cancellationToken)
        )
        {
            return Result<UserAccountDto>.Failure(
                UserAccountErrors.ReactivationRequiresAssignment()
            );
        }

        var updated = UserAccountDocuments.Touch(target, currentAccess.UserId, clock) with
        {
            IsActive = request.IsActive,
        };
        var update = await store.UpdateAsync(updated, request.AccessVersion, cancellationToken);
        if (update.IsFailure)
        {
            return Result<UserAccountDto>.Failure(update.Error);
        }

        var invalidation = await identity.InvalidateSessionsAsync(target.Id, cancellationToken);
        if (invalidation.IsFailure)
        {
            return Result<UserAccountDto>.Failure(invalidation.Error);
        }

        audit.Change(UserAuditDefinitions.IsActive.Change(target.IsActive, request.IsActive));
        return await UserAccountDocuments.ReadAsync(
            store,
            accessStore,
            target.Id,
            cancellationToken
        );
    }
}

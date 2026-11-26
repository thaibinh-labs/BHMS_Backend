using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

internal static class UserAccountDocuments
{
    internal static async Task<Result<UserAccountSnapshot>> TargetAsync(
        IUserAccountStore store,
        Guid userId,
        Guid? expectedVersion,
        CancellationToken cancellationToken
    )
    {
        var account = await store.GetAsync(userId, cancellationToken);
        if (account is null)
        {
            return Result<UserAccountSnapshot>.Failure(UserAccountErrors.NotFound(userId));
        }

        if (expectedVersion is { } version && version != account.AccessVersion)
        {
            return Result<UserAccountSnapshot>.Failure(UserAccountErrors.Concurrency());
        }

        return Result<UserAccountSnapshot>.Success(account);
    }

    internal static async Task<Result<UserAccountDto>> ReadAsync(
        IUserAccountStore store,
        IAccessStore accessStore,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var target = await TargetAsync(store, userId, null, cancellationToken);
        if (target.IsFailure)
        {
            return Result<UserAccountDto>.Failure(target.Error);
        }

        var account = target.Value;
        var access = await accessStore.GetUserAccessAsync(userId, cancellationToken);
        if (access is null)
        {
            return Result<UserAccountDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.User, userId)
            );
        }
        return Result<UserAccountDto>.Success(
            new UserAccountDto(
                account.Id,
                account.LoginIdentifier,
                account.DisplayName,
                account.IsActive,
                access.IsGlobalOwner,
                account.AccessVersion,
                access.Assignments,
                account.CreatedAtUtc,
                account.CreatedByUserId,
                account.LastModifiedAtUtc,
                account.LastModifiedByUserId
            )
        );
    }

    internal static UserAccountSnapshot Touch(
        UserAccountSnapshot account,
        Guid actorId,
        TimeProvider clock
    ) =>
        account with
        {
            AccessVersion = Guid.NewGuid(),
            LastModifiedAtUtc = clock.GetUtcNow(),
            LastModifiedByUserId = actorId,
        };
}

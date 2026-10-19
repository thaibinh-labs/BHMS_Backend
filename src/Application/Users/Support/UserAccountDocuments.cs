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
            return Result<UserAccountSnapshot>.Failure(
                UserAccountErrors.Concurrency(account.AccessVersion)
            );
        }

        return Result<UserAccountSnapshot>.Success(account);
    }

    internal static async Task<Result<UserAccountDto>> ReadAsync(
        IUserAccountStore store,
        IAccessService accessService,
        Guid actorId,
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
        var accessResult = await accessService.GetUserAccessAsync(
            actorId,
            userId,
            cancellationToken
        );
        if (accessResult.IsFailure)
        {
            return Result<UserAccountDto>.Failure(accessResult.Error);
        }

        var access = accessResult.Value;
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

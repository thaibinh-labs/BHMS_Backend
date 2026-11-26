using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed class GetUserAccountQueryHandler(
    IUser user,
    IUserAccountStore store,
    IAccessStore accessStore,
    IAccessReader access
) : IRequestHandler<GetUserAccountQuery, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        GetUserAccountQuery request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Result<UserAccountDto>.Failure(ApplicationErrors.Unauthenticated());
        }

        var actor = await access.GetAccessSnapshotAsync(actorId, cancellationToken);
        var authorization = UserAccountPolicy.RequireOwner(
            await access.HasGlobalPropertyAccessAsync(actorId, cancellationToken),
            actor.Capabilities
        );
        if (authorization.IsFailure)
        {
            return Result<UserAccountDto>.Failure(authorization.Error);
        }

        return await UserAccountDocuments.ReadAsync(
            store,
            accessStore,
            request.UserId,
            cancellationToken
        );
    }
}

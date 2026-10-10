using System.Runtime.ExceptionServices;
using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Application.Users;

public sealed class GetUserAccountQueryHandler(IUser user, IUserAccountStore store, IAccessService access)
    : IRequestHandler<GetUserAccountQuery, UserAccountDocument>
{
    public async Task<UserAccountDocument> Handle(GetUserAccountQuery request, CancellationToken cancellationToken)
    {
        var actorId = user.Id ?? throw new UnauthorizedAccessException();
        var actor = await access.GetAccessSnapshotAsync(actorId, cancellationToken);
        try
        {
            UserAccountPolicy.RequireOwner(
                await access.HasGlobalPropertyAccessAsync(actorId, cancellationToken), actor.Capabilities);
        }
        catch (UserAccountRejection rejection)
        {
            ExceptionDispatchInfo.Capture(rejection.Failure).Throw();
        }
        return await UserAccountDocuments.ReadAsync(store, access, actorId, request.UserId, cancellationToken);
    }
}

using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed class GetUserAccountQueryHandler(IUserAccountStore store, IAccessStore accessStore)
    : IRequestHandler<GetUserAccountQuery, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        GetUserAccountQuery request,
        CancellationToken cancellationToken
    )
    {
        // Only the Owner holds the global capability this query requires.
        return await UserAccountDocuments.ReadAsync(
            store,
            accessStore,
            request.UserId,
            cancellationToken
        );
    }
}

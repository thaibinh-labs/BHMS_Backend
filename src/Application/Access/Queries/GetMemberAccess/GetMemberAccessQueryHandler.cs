using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public sealed class GetMemberAccessQueryHandler(IAccessStore store, IUserAccountStore accounts)
    : IRequestHandler<GetMemberAccessQuery, Result<MemberAccessDto>>
{
    public async Task<Result<MemberAccessDto>> Handle(
        GetMemberAccessQuery request,
        CancellationToken cancellationToken
    )
    {
        var access = await store.GetMemberAccessAsync(
            request.UserId,
            request.PropertyId,
            cancellationToken
        );
        return access.IsFailure
            ? Result<MemberAccessDto>.Failure(access.Error)
            : await MemberAccessDocuments.ToDtoAsync(
                access.Value,
                request.UserId,
                accounts,
                cancellationToken
            );
    }
}

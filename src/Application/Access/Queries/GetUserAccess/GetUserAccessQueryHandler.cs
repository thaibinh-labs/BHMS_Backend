using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public sealed class GetUserAccessQueryHandler(IAccessStore store)
    : IRequestHandler<GetUserAccessQuery, Result<UserAccessDto>>
{
    public async Task<Result<UserAccessDto>> Handle(
        GetUserAccessQuery request,
        CancellationToken cancellationToken
    ) =>
        await store.GetUserAccessAsync(request.UserId, cancellationToken) is { } access
            ? Result<UserAccessDto>.Success(access)
            : Result<UserAccessDto>.Failure(
                AccessErrors.NotFound(ResourceNames.User, request.UserId)
            );
}

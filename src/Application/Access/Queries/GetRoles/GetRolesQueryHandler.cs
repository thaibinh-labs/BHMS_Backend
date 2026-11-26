using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public sealed class GetRolesQueryHandler(IAccessStore store)
    : IRequestHandler<GetRolesQuery, Result<IReadOnlyCollection<RoleAccessDto>>>
{
    public async Task<Result<IReadOnlyCollection<RoleAccessDto>>> Handle(
        GetRolesQuery request,
        CancellationToken cancellationToken
    ) =>
        Result<IReadOnlyCollection<RoleAccessDto>>.Success(
            await store.ListRolesAsync(null, cancellationToken)
        );
}

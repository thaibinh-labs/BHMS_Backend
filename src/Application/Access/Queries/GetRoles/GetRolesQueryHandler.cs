using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed class GetRolesQueryHandler(IUser user, IAccessStore store, IAccessReader reader)
    : IRequestHandler<GetRolesQuery, Result<IReadOnlyCollection<RoleAccessDto>>>,
        IRequestHandler<GetPropertyRolesQuery, Result<IReadOnlyCollection<RoleAccessDto>>>
{
    public async Task<Result<IReadOnlyCollection<RoleAccessDto>>> Handle(
        GetRolesQuery request,
        CancellationToken cancellationToken
    ) =>
        Result<IReadOnlyCollection<RoleAccessDto>>.Success(
            await store.ListRolesAsync(null, cancellationToken)
        );

    public async Task<Result<IReadOnlyCollection<RoleAccessDto>>> Handle(
        GetPropertyRolesQuery request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Result<IReadOnlyCollection<RoleAccessDto>>.Failure(
                ApplicationErrors.Unauthenticated()
            );
        }
        var actor = await reader.GetPropertyAccessAsync(
            actorId,
            request.PropertyId,
            cancellationToken
        );
        if (actor.IsFailure)
        {
            return Result<IReadOnlyCollection<RoleAccessDto>>.Failure(actor.Error);
        }
        if (
            !actor.Value.EffectiveCapabilities.Contains(Capabilities.AccessRolesManage)
            && !actor.Value.EffectiveCapabilities.Contains(Capabilities.AccessUsersManage)
        )
        {
            return Result<IReadOnlyCollection<RoleAccessDto>>.Failure(AccessErrors.Forbidden());
        }
        return Result<IReadOnlyCollection<RoleAccessDto>>.Success(
            await store.ListRolesAsync(request.PropertyId, cancellationToken)
        );
    }
}

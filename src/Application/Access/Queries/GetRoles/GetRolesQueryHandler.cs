using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Application.Access;

public sealed class GetRolesQueryHandler
    : IRequestHandler<GetRolesQuery, Result<IReadOnlyCollection<RoleDto>>>
{
    private static readonly IReadOnlyCollection<RoleDto> s_roles = Roles
        .PropertyRoles.Select(role => new RoleDto(
            role,
            CapabilityCatalog.DefaultRoleMappings[role].Order(StringComparer.Ordinal).ToArray()
        ))
        .ToArray();

    public Task<Result<IReadOnlyCollection<RoleDto>>> Handle(
        GetRolesQuery request,
        CancellationToken cancellationToken
    ) => Task.FromResult(Result<IReadOnlyCollection<RoleDto>>.Success(s_roles));
}

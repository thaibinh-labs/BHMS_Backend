using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: the default roles.</summary>
[Authorize(Capabilities.AccessRolesManage)]
public sealed record GetRolesQuery : IRequest<Result<IReadOnlyCollection<RoleAccessDto>>>;

/// <summary>The roles a member can be given at one Property.</summary>
/// <remarks>
/// Either access.roles.manage or access.users.manage is enough; <c>[Authorize]</c> attributes
/// all apply, so the declared check is membership and the handler checks the either-of.
/// </remarks>
[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetPropertyRolesQuery(Guid PropertyId)
    : IRequest<Result<IReadOnlyCollection<RoleAccessDto>>>,
        IPropertyRequest;

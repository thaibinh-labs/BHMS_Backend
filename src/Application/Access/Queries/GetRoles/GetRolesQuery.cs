using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: the fixed roles a member can be given.</summary>
[Authorize(Capabilities.AccessUsersManage)]
public sealed record GetRolesQuery : IRequest<Result<IReadOnlyCollection<RoleAccessDto>>>;

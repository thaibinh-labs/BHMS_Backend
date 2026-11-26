using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record GetUserAccessQuery(Guid UserId) : IRequest<Result<UserAccessDto>>;

using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record GetUserAccountQuery(Guid UserId) : IRequest<Result<UserAccountDto>>;

using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

[Authorize(Capabilities.AccessUsersManage, AuthorizationScope.Property)]
public sealed record GetMemberAccessQuery(Guid PropertyId, Guid UserId)
    : IRequest<Result<MemberAccessDto>>,
        IPropertyRequest;

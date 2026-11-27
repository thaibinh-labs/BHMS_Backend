using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Audited(AuditAction.SetUserStatus)]
[Authorize(Capabilities.AccessUsersManage)]
public sealed record SetUserAccountStatusCommand(
    Guid UserId,
    Guid AccessVersion,
    bool IsActive,
    string Reason
) : IRequest<Result<UserAccountDto>>, ITransactionalRequest;

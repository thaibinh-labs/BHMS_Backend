using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Audited(AuditAction.ResetUserPassword)]
[Authorize(Capabilities.AccessUsersManage)]
public sealed record ResetUserPasswordCommand(
    Guid UserId,
    Guid AccessVersion,
    string NewPassword,
    string Reason
) : IRequest<Result<UserAccountDto>>, ITransactionalRequest;

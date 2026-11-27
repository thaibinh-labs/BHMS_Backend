using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Audited(AuditAction.UpdateUserProfile)]
[Authorize(Capabilities.AccessUsersManage)]
public sealed record UpdateUserAccountCommand(
    Guid UserId,
    Guid AccessVersion,
    string DisplayName,
    string Reason
) : IRequest<Result<UserAccountDto>>, ITransactionalRequest
{
    IReadOnlyDictionary<string, Func<ApplicationError>> ITransactionalRequest.UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [AccessConstraintNames.UserNameUnique] = UserAccountErrors.DuplicateLogin,
        };
}

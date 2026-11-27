using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Audited(AuditAction.CreateUser)]
[Authorize(Capabilities.AccessUsersManage)]
public sealed record CreateUserAccountCommand(
    UserProfile Profile,
    InitialCredentials Credentials,
    InitialUserAccess Access,
    string Reason
) : IRequest<Result<UserAccountDto>>, ITransactionalRequest
{
    IReadOnlyDictionary<string, Func<ApplicationError>> ITransactionalRequest.UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [AccessConstraintNames.UserNameUnique] = UserAccountErrors.DuplicateLogin,
        };
}

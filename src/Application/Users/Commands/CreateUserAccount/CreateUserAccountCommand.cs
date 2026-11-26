using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record CreateUserAccountCommand(
    UserProfile Profile,
    InitialCredentials Credentials,
    InitialUserAccess Access,
    string Reason
) : IRequest<Result<UserAccountDto>>, IAuditedRequest, ITransactionalRequest
{
    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        UserAuditDefinitions.For(Common.Auditing.AuditAction.CreateUser);

    Guid? IAuditedRequest.AuditResourceId => null;

    Guid? IAuditedRequest.AuditPropertyId => null;

    string? IAuditedRequest.AuditWorkflowReference => null;

    IReadOnlyDictionary<string, Func<ApplicationError>> ITransactionalRequest.UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [AccessConstraintNames.UserNameUnique] = UserAccountErrors.DuplicateLogin,
        };
}

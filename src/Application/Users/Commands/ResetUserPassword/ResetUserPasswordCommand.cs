using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record ResetUserPasswordCommand(
    Guid UserId,
    Guid AccessVersion,
    string NewPassword,
    string Reason
) : IRequest<Result<UserAccountDto>>, IAuditedRequest, ITransactionalRequest
{
    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        UserAuditDefinitions.For(Common.Auditing.AuditAction.ResetUserPassword);

    Guid? IAuditedRequest.AuditResourceId => UserId;

    Guid? IAuditedRequest.AuditPropertyId => null;

    string? IAuditedRequest.AuditWorkflowReference => null;
}

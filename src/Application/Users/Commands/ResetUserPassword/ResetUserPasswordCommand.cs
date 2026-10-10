using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record ResetUserPasswordCommand(
    Guid UserId,
    Guid AccessVersion,
    string NewPassword,
    string Reason) : IRequest<UserAccountDocument>, IAuditedRequest
{
    string IAuditedRequest.AuditAction => Common.Auditing.AuditAction.ResetUserPassword;
    string IAuditedRequest.AuditResourceType => Common.Auditing.AuditResourceType.User;
    Guid? IAuditedRequest.AuditResourceId => UserId;
    Guid? IAuditedRequest.AuditPropertyId => null;
    string? IAuditedRequest.AuditWorkflowReference => null;
}

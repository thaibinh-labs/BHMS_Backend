using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record UpdateUserAccountCommand(
    Guid UserId,
    Guid AccessVersion,
    string DisplayName,
    string Reason) : IRequest<UserAccountDocument>, IAuditedRequest
{
    string IAuditedRequest.AuditAction => Common.Auditing.AuditAction.UpdateUserProfile;
    string IAuditedRequest.AuditResourceType => Common.Auditing.AuditResourceType.User;
    Guid? IAuditedRequest.AuditResourceId => UserId;
    Guid? IAuditedRequest.AuditPropertyId => null;
    string? IAuditedRequest.AuditWorkflowReference => null;
}

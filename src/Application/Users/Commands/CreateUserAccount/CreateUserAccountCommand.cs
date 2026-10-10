using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

[Authorize(Capabilities.AccessUsersManage)]
public sealed record CreateUserAccountCommand(
    UserProfile Profile,
    InitialCredentials Credentials,
    InitialUserAccess Access,
    string Reason) : IRequest<UserAccountDocument>, IAuditedRequest
{
    string IAuditedRequest.AuditAction => Common.Auditing.AuditAction.CreateUser;
    string IAuditedRequest.AuditResourceType => Common.Auditing.AuditResourceType.User;
    Guid? IAuditedRequest.AuditResourceId => null;
    Guid? IAuditedRequest.AuditPropertyId => null;
    string? IAuditedRequest.AuditWorkflowReference => null;
}

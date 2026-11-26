using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

[Authorize(Common.Security.Capabilities.AccessRolesManage, AuthorizationScope.Property)]
public sealed record CreatePropertyRoleCommand(
    Guid PropertyId,
    string Name,
    IReadOnlyCollection<string> Capabilities
) : IRequest<Result<RoleAccessDto>>, IPropertyRequest, IAuditedRequest
{
    internal static AuditOperationDefinition Operation { get; } =
        AccessAuditDefinitions.For(Common.Auditing.AuditAction.CreateRole);

    AuditOperationDefinition IAuditedRequest.AuditOperation => Operation;

    Guid? IAuditedRequest.AuditResourceId => null;

    Guid? IAuditedRequest.AuditPropertyId => PropertyId;

    string? IAuditedRequest.AuditWorkflowReference => null;
}

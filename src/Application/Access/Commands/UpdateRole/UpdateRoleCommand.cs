using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: changes a default role's capabilities and status.</summary>
[Authorize(Common.Security.Capabilities.AccessRolesManage)]
public sealed record UpdateRoleCommand(
    Guid RoleId,
    Guid Version,
    IReadOnlyCollection<string> Capabilities,
    bool IsActive
) : IRequest<Result<RoleAccessDto>>, IAuditedRequest
{
    internal static AuditOperationDefinition Operation { get; } =
        AccessAuditDefinitions.For(Common.Auditing.AuditAction.SetRoleCapabilities);

    AuditOperationDefinition IAuditedRequest.AuditOperation => Operation;

    Guid? IAuditedRequest.AuditResourceId => RoleId;

    Guid? IAuditedRequest.AuditPropertyId => null;

    string? IAuditedRequest.AuditWorkflowReference => null;
}

/// <summary>Changes a Property's own role.</summary>
[Authorize(Common.Security.Capabilities.AccessRolesManage, AuthorizationScope.Property)]
public sealed record UpdatePropertyRoleCommand(
    Guid PropertyId,
    Guid RoleId,
    Guid Version,
    IReadOnlyCollection<string> Capabilities,
    bool IsActive
) : IRequest<Result<RoleAccessDto>>, IPropertyRequest, IAuditedRequest
{
    AuditOperationDefinition IAuditedRequest.AuditOperation => UpdateRoleCommand.Operation;

    Guid? IAuditedRequest.AuditResourceId => RoleId;

    Guid? IAuditedRequest.AuditPropertyId => PropertyId;

    string? IAuditedRequest.AuditWorkflowReference => null;
}

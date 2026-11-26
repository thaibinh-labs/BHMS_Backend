using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Replaces a member's role and extra capabilities at one Property; no role ends it.</summary>
[Authorize(Capabilities.AccessUsersManage, AuthorizationScope.Property)]
public sealed record ReplaceMemberAccessCommand(
    Guid PropertyId,
    Guid UserId,
    Guid AccessVersion,
    Guid? RoleId,
    IReadOnlyCollection<string> ExtraCapabilities
) : IRequest<Result<MemberAccessDto>>, IPropertyRequest, IAuditedRequest
{
    internal static AuditOperationDefinition Operation { get; } =
        AccessAuditDefinitions.For(Common.Auditing.AuditAction.ReplacePropertyAccess);

    AuditOperationDefinition IAuditedRequest.AuditOperation => Operation;

    Guid? IAuditedRequest.AuditResourceId => UserId;

    Guid? IAuditedRequest.AuditPropertyId => PropertyId;

    string? IAuditedRequest.AuditWorkflowReference => null;
}

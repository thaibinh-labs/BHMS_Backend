using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: replaces a user's global Owner status and every Property membership.</summary>
[Authorize(Capabilities.AccessUsersManage)]
public sealed record ReplaceUserAccessCommand(
    Guid UserId,
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments
) : IRequest<Result<UserAccessDto>>, IAuditedRequest, ITransactionalRequest
{
    internal static AuditOperationDefinition Operation { get; } =
        AccessAuditDefinitions.For(Common.Auditing.AuditAction.ReplaceUserAccess);

    AuditOperationDefinition IAuditedRequest.AuditOperation => Operation;

    Guid? IAuditedRequest.AuditResourceId => UserId;

    Guid? IAuditedRequest.AuditPropertyId => null;

    string? IAuditedRequest.AuditWorkflowReference => null;
}

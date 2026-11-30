using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: replaces a user's global Owner status and every Property membership.</summary>
[Audited(AuditAction.ReplaceUserAccess)]
[Authorize(Capabilities.AccessUsersManage)]
public sealed record ReplaceUserAccessCommand(
    Guid UserId,
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments
) : IRequest<Result<UserAccountDto>>, ITransactionalRequest;

using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

public static class UserAccountPolicy
{
    public const string LastActiveOwnerError = "At least one active Owner must remain.";

    public static Result RequireOwner(
        bool hasGlobalPropertyAccess,
        IReadOnlyCollection<string> globalCapabilities
    ) =>
        !globalCapabilities.Contains(Capabilities.AccessUsersManage)
            ? Result.Failure(ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability))
        : !hasGlobalPropertyAccess
            ? Result.Failure(
                ApplicationErrors.Forbidden(AuditReasonCode.GlobalPropertyScopeRequired)
            )
        : Result.Success();

    public static Result RequireOtherAccount(Guid actorId, Guid targetId) =>
        actorId == targetId
            ? Result.Failure(ApplicationErrors.Forbidden(AuditReasonCode.SelfAssignment))
            : Result.Success();
}

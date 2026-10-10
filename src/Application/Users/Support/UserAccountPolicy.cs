using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

public static class UserAccountPolicy
{
    public const string LastActiveOwnerError = "At least one active Owner must remain.";

    public static void RequireOwner(bool hasGlobalPropertyAccess, IReadOnlyCollection<string> globalCapabilities)
    {
        if (!globalCapabilities.Contains(Capabilities.AccessUsersManage))
        {
            throw new UserAccountRejection(new ForbiddenAccessException(), AuditReasonCode.MissingCapability);
        }
        if (!hasGlobalPropertyAccess)
        {
            throw new UserAccountRejection(new ForbiddenAccessException(), AuditReasonCode.GlobalPropertyScopeRequired);
        }
    }

    public static void RequireOtherAccount(Guid actorId, Guid targetId)
    {
        if (actorId == targetId)
        {
            throw new UserAccountRejection(new ForbiddenAccessException(), AuditReasonCode.SelfAssignment);
        }
    }
}

internal sealed class UserAccountRejection(Exception failure, string reasonCode)
    : Exception("Account operation rejected.")
{
    public Exception Failure { get; } = failure;
    public string ReasonCode { get; } = reasonCode;
}

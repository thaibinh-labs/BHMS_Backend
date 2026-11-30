using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public static class UserAccountPolicy
{
    public const string LastActiveOwnerError = "At least one active Owner must remain.";

    public static Result RequireOtherAccount(Guid actorId, Guid targetId) =>
        actorId == targetId
            ? Result.Failure(ApplicationErrors.Forbidden(AuditReasonCode.SelfAssignment))
            : Result.Success();
}

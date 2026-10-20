using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public static class UserAccountErrors
{
    public static ApplicationError NotFound(Guid id) =>
        ApplicationErrors.NotFound("User", id, AuditReasonCode.TargetNotFound);

    public static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.UserConcurrencyConflict);

    public static ApplicationError DuplicateLogin() =>
        ApplicationErrors.Duplicate(
            "The login identifier is already in use.",
            denialReason: AuditReasonCode.UserDuplicateLogin
        );
}

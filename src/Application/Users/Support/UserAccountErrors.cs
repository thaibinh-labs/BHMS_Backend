using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Messages;

namespace BHMS_Backend.Application.Users;

public static class UserAccountErrors
{
    public static ApplicationError NotFound(Guid id) =>
        ApplicationErrors.NotFound(ResourceNames.User, id, AuditReasonCode.TargetNotFound);

    public static ApplicationError Concurrency() =>
        ApplicationErrors.Concurrency(denialReason: AuditReasonCode.UserConcurrencyConflict);

    public static ApplicationError DuplicateLogin() =>
        ApplicationErrors.Duplicate(
            UserMessages.DuplicateLogin,
            denialReason: AuditReasonCode.UserDuplicateLogin
        );

    public static ApplicationError LastActiveOwner() =>
        ApplicationErrors.Lifecycle(UserMessages.LastActiveOwner, AuditReasonCode.LastActiveOwner);

    public static ApplicationError ReactivationRequiresAssignment() =>
        ApplicationErrors.Lifecycle(
            UserMessages.ReactivationAssignmentRequired,
            AuditReasonCode.InvalidAssignment
        );
}

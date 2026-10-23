using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public static class AccessErrors
{
    public static ApplicationError Forbidden(string reason = AuditReasonCode.MissingCapability) =>
        ApplicationErrors.Forbidden(reason);

    public static ApplicationError NotFound(string resource, Guid id) =>
        ApplicationErrors.NotFound(resource, id, AuditReasonCode.TargetNotFound);

    public static ApplicationError DuplicateRole() =>
        ApplicationErrors.Duplicate(
            AccessMessages.DuplicateRole,
            denialReason: AuditReasonCode.DuplicateRole
        );

    public static ApplicationError Concurrency(string message, bool audit = true) =>
        ApplicationErrors.Concurrency(
            message,
            denialReason: audit ? AuditReasonCode.AccessConcurrencyConflict : null
        );

    public static ApplicationError LastActiveOwner() =>
        ApplicationErrors.Lifecycle(
            AccessMessages.LastActiveOwner,
            AuditReasonCode.LastActiveOwner
        );

    public static ApplicationError ProtectedOwnerInvariant() =>
        ApplicationErrors.Lifecycle(
            AccessMessages.ProtectedOwnerInvariant,
            AuditReasonCode.ProtectedOwner
        );
}

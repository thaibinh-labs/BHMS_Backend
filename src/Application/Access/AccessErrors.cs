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
            "A role with the same name already exists in this Property.",
            denialReason: AuditReasonCode.DuplicateRole
        );

    public static ApplicationError Concurrency(string message, bool audit = true) =>
        ApplicationErrors.Concurrency(
            message,
            denialReason: audit ? AuditReasonCode.AccessConcurrencyConflict : null
        );
}

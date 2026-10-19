using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public static class AccessErrors
{
    public static ApplicationError Unauthenticated() => new(ApplicationErrorKind.Unauthenticated);

    public static ApplicationError Forbidden(string reason = AuditReasonCode.MissingCapability) =>
        new(ApplicationErrorKind.Forbidden, denialReasonCode: reason);

    public static ApplicationError NotFound(string resource, Guid id) =>
        new(
            ApplicationErrorKind.NotFound,
            $"Queried object {id:D} was not found, Key: {resource}",
            denialReasonCode: AuditReasonCode.TargetNotFound
        );

    public static ApplicationError Validation(
        string field,
        string message,
        string? reason = null
    ) =>
        new(
            ApplicationErrorKind.Validation,
            fieldErrors: new Dictionary<string, string[]> { [field] = [message] },
            denialReasonCode: reason
        );

    public static ApplicationError Lifecycle(string message, string reason) =>
        new(ApplicationErrorKind.Lifecycle, message, denialReasonCode: reason);

    public static ApplicationError DuplicateRole() =>
        new(
            ApplicationErrorKind.Duplicate,
            "A role with the same name already exists in this Property.",
            denialReasonCode: AuditReasonCode.DuplicateRole
        );

    public static ApplicationError Concurrency(string message, bool audit = true) =>
        new(
            ApplicationErrorKind.Concurrency,
            message,
            denialReasonCode: audit ? AuditReasonCode.AccessConcurrencyConflict : null
        );
}

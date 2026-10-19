using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public static class UserAccountErrors
{
    public static ApplicationError Unauthenticated() => new(ApplicationErrorKind.Unauthenticated);

    public static ApplicationError Forbidden(string reason) =>
        new(ApplicationErrorKind.Forbidden, denialReasonCode: reason);

    public static ApplicationError NotFound(Guid id) =>
        new(
            ApplicationErrorKind.NotFound,
            $"Queried object {id:D} was not found, Key: User",
            denialReasonCode: AuditReasonCode.TargetNotFound
        );

    public static ApplicationError Concurrency(Guid? version = null) =>
        new(
            ApplicationErrorKind.Concurrency,
            version is null
                ? "The account changed concurrently. Reload and retry."
                : "The account changed. Reload and retry.",
            currentVersion: version?.ToString("D"),
            denialReasonCode: AuditReasonCode.UserConcurrencyConflict
        );

    public static ApplicationError DuplicateLogin() =>
        new(
            ApplicationErrorKind.Duplicate,
            "The login identifier is already in use.",
            denialReasonCode: AuditReasonCode.UserDuplicateLogin
        );

    public static ApplicationError Lifecycle(string message, string reason) =>
        new(ApplicationErrorKind.Lifecycle, message, denialReasonCode: reason);

    public static ApplicationError Validation(
        IReadOnlyDictionary<string, string[]> fields,
        string reason
    ) => new(ApplicationErrorKind.Validation, fieldErrors: fields, denialReasonCode: reason);
}

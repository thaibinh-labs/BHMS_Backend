using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Common.Results;

/// <summary>Constructs expected errors without inferring business or audit policy.</summary>
public static class ApplicationErrors
{
    public static ApplicationError Unauthenticated() => new(ApplicationErrorKind.Unauthenticated);

    public static ApplicationError Forbidden(string? denialReason = null) =>
        new(ApplicationErrorKind.Forbidden, denialReasonCode: denialReason);

    public static ApplicationError NotFound(
        string resource,
        Guid id,
        string? denialReason = null
    ) =>
        new(
            ApplicationErrorKind.NotFound,
            MessageText.Format(CommonMessages.NotFound, id, resource),
            denialReasonCode: denialReason
        );

    public static ApplicationError Validation(
        string field,
        string message,
        string? denialReason = null
    ) => Validation(new Dictionary<string, string[]> { [field] = [message] }, denialReason);

    public static ApplicationError Validation(
        IReadOnlyDictionary<string, string[]> fields,
        string? denialReason = null
    ) => new(ApplicationErrorKind.Validation, fieldErrors: fields, denialReasonCode: denialReason);

    public static ApplicationError Duplicate(string message, string? denialReason = null) =>
        new(ApplicationErrorKind.Duplicate, message, denialReasonCode: denialReason);

    public static ApplicationError Lifecycle(string message, string? denialReason = null) =>
        new(ApplicationErrorKind.Lifecycle, message, denialReasonCode: denialReason);

    public static ApplicationError Concurrency(
        string? message = null,
        string? currentVersion = null,
        string? denialReason = null
    ) =>
        new(
            ApplicationErrorKind.Concurrency,
            message ?? CommonMessages.ConcurrencyConflict,
            currentVersion: currentVersion,
            denialReasonCode: denialReason
        );
}

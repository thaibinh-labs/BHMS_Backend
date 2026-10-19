using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties;

internal static class PropertyErrors
{
    internal static ApplicationError Unauthenticated() => new(ApplicationErrorKind.Unauthenticated);

    internal static ApplicationError Forbidden(string? denialReason = null) =>
        new(ApplicationErrorKind.Forbidden, denialReasonCode: denialReason);

    internal static ApplicationError NotFound(
        string resource,
        Guid id,
        string? denialReason = null
    ) =>
        // Preserve the detail produced by the existing Ardalis constructor call sites.
        new(
            ApplicationErrorKind.NotFound,
            $"Queried object {id:D} was not found, Key: {resource}",
            denialReasonCode: denialReason
        );

    internal static ApplicationError Lifecycle(string message, string denialReason) =>
        new(ApplicationErrorKind.Lifecycle, message, denialReasonCode: denialReason);

    internal static ApplicationError Duplicate(string message) =>
        new(ApplicationErrorKind.Duplicate, message);

    internal static ApplicationError Concurrency(string message, uint? currentVersion = null) =>
        new(
            ApplicationErrorKind.Concurrency,
            message,
            currentVersion: currentVersion?.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )
        );
}

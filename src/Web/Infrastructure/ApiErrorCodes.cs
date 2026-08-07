namespace BHMS_Backend.Web.Infrastructure;

/// <summary>
/// Stable machine-readable codes in the public API error contract.
/// </summary>
internal static class ApiErrorCodes
{
    internal const string ValidationFailed = "validation_failed";
    internal const string AuthenticationRequired = "authentication_required";
    internal const string Forbidden = "forbidden";
    internal const string ResourceNotFound = "resource_not_found";
    internal const string DuplicateResource = "duplicate_resource";
    internal const string LifecycleConflict = "lifecycle_conflict";
    internal const string ConcurrencyConflict = "concurrency_conflict";
    internal const string Conflict = "conflict";
    internal const string UnexpectedError = "unexpected_error";
    internal const string HttpError = "http_error";
}

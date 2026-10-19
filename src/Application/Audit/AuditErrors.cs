using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public static class AuditErrors
{
    public static ApplicationError Unauthenticated() => new(ApplicationErrorKind.Unauthenticated);

    public static ApplicationError Forbidden() => new(ApplicationErrorKind.Forbidden);

    public static ApplicationError NotFound(string resource, Guid id) =>
        new(ApplicationErrorKind.NotFound, $"Queried object {id:D} was not found, Key: {resource}");

    public static ApplicationError InvalidCursor() =>
        new(
            ApplicationErrorKind.Validation,
            fieldErrors: new Dictionary<string, string[]>
            {
                ["cursor"] = ["The continuation is invalid or access changed. Restart the search."],
            }
        );
}

using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public static class AuditErrors
{
    public static ApplicationError InvalidCursor() =>
        ApplicationErrors.Validation(
            "cursor",
            "The continuation is invalid or access changed. Restart the search."
        );
}

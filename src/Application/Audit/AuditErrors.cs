using BHMS_Backend.Application.Audit.Messages;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public static class AuditErrors
{
    public static ApplicationError InvalidCursor() =>
        ApplicationErrors.Validation(AuditFields.Cursor, AuditMessages.InvalidCursor);
}

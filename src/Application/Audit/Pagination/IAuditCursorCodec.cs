using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public interface IAuditCursorCodec
{
    string Protect(AuditCursor cursor);

    Result<AuditCursor> Unprotect(string token);
}

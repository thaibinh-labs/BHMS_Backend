using System.Security.Cryptography;
using System.Text.Json;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Results;
using Microsoft.AspNetCore.DataProtection;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditCursorCodec(IDataProtectionProvider provider) : IAuditCursorCodec
{
    private readonly IDataProtector _protector = provider.CreateProtector(
        "BHMS.AuditRead.Cursor.v1"
    );

    public string Protect(AuditCursor cursor) =>
        _protector.Protect(JsonSerializer.Serialize(cursor));

    public Result<AuditCursor> Unprotect(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > AuditReadLimits.CursorMaxLength)
        {
            return Result<AuditCursor>.Failure(AuditErrors.InvalidCursor());
        }

        try
        {
            var cursor = JsonSerializer.Deserialize<AuditCursor>(_protector.Unprotect(token));
            return cursor is null
                ? Result<AuditCursor>.Failure(AuditErrors.InvalidCursor())
                : Result<AuditCursor>.Success(cursor);
        }
        catch (Exception exception)
            when (exception is CryptographicException or JsonException or FormatException)
        {
            return Result<AuditCursor>.Failure(AuditErrors.InvalidCursor());
        }
    }
}

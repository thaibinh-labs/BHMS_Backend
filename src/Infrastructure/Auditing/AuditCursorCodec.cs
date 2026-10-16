using System.Security.Cryptography;
using System.Text.Json;
using BHMS_Backend.Application.Audit;
using Microsoft.AspNetCore.DataProtection;

namespace BHMS_Backend.Infrastructure.Auditing;

public sealed class AuditCursorCodec(IDataProtectionProvider provider) : IAuditCursorCodec
{
    private readonly IDataProtector _protector = provider.CreateProtector("BHMS.AuditRead.Cursor.v1");

    public string Protect(AuditCursor cursor) => _protector.Protect(JsonSerializer.Serialize(cursor));

    public AuditCursor Unprotect(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 8192)
        {
            throw AuditReadSession.InvalidCursor();
        }

        try
        {
            return JsonSerializer.Deserialize<AuditCursor>(_protector.Unprotect(token))
                ?? throw AuditReadSession.InvalidCursor();
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or FormatException)
        {
            throw AuditReadSession.InvalidCursor();
        }
    }
}

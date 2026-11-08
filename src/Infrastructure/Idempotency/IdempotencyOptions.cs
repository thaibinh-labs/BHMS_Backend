namespace BHMS_Backend.Infrastructure.Idempotency;

public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    /// <summary>Base64 HMAC key of at least 32 bytes. Never change it: stored digests stop matching.</summary>
    public string DigestKey { get; init; } = string.Empty;

    public string DigestKeyId { get; init; } = string.Empty;

    public static bool AreValid(IdempotencyOptions options) =>
        options.DigestKeyId is { Length: > 0 and <= 32 } && TryGetKey(options, out _);

    internal static bool TryGetKey(IdempotencyOptions options, out byte[] key)
    {
        key = [];
        var buffer = new byte[options.DigestKey.Length];
        if (!Convert.TryFromBase64String(options.DigestKey, buffer, out var length) || length < 32)
        {
            return false;
        }
        key = buffer[..length];
        return true;
    }
}

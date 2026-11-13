namespace BHMS_Backend.Infrastructure.Idempotency;

/// <summary>
/// One Idempotency-Key per actor: the kept request identity plus a copy of its
/// response for <see cref="IdempotencyStore.ReceiptLifetime"/>.
/// </summary>
public sealed class IdempotencyRecord
{
    public Guid Id { get; set; }
    public Guid ActorId { get; set; }
    public byte[] KeyDigest { get; set; } = [];
    public byte[] IntentDigest { get; set; } = [];
    public string DigestKeyId { get; set; } = string.Empty;
    public int IntentVersion { get; set; }
    public DateTimeOffset RegisteredAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int? ResponseStatus { get; set; }
    public string? ResponseLocation { get; set; }
    public string? ResponseBody { get; set; }
    public DateTimeOffset? ReceiptExpiresAt { get; set; }
}

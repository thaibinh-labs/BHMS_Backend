namespace BHMS_Backend.Domain.Tenants;

/// <summary>
/// One file of the Tenant's identity document. The bytes live in private blob storage; this row
/// holds only where they are and what they are. The content type is the one the server detected.
/// </summary>
public sealed class TenantAttachment : BaseEntity
{
    public const long MaxSize = 5 * 1024 * 1024;
    public const int ContentTypeMaxLength = 100;
    public const int BlobKeyMaxLength = 200;

    private TenantAttachment() { }

    public Guid TenantId { get; private set; }
    public string Side { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long Size { get; private set; }
    public string BlobKey { get; private set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>Points the side at a new file and returns the key of the file it replaces.</summary>
    internal string Replace(string contentType, long size, string blobKey, DateTimeOffset now)
    {
        var previous = BlobKey;
        var next = Create(TenantId, Side, contentType, size, blobKey, now);
        ContentType = next.ContentType;
        Size = next.Size;
        BlobKey = next.BlobKey;
        UploadedAt = next.UploadedAt;

        return previous;
    }

    internal static TenantAttachment Create(
        Guid tenantId,
        string side,
        string contentType,
        long size,
        string blobKey,
        DateTimeOffset now
    )
    {
        if (!AttachmentSide.IsValid(side))
        {
            throw new ArgumentException("A valid side is required.", nameof(side));
        }
        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > ContentTypeMaxLength)
        {
            throw new ArgumentException("A valid content type is required.", nameof(contentType));
        }
        if (size is < 1 or > MaxSize)
        {
            throw new ArgumentException("The file size is out of range.", nameof(size));
        }
        if (string.IsNullOrWhiteSpace(blobKey) || blobKey.Length > BlobKeyMaxLength)
        {
            throw new ArgumentException("A valid blob key is required.", nameof(blobKey));
        }
        return new TenantAttachment
        {
            TenantId = tenantId,
            Side = side,
            ContentType = contentType,
            Size = size,
            BlobKey = blobKey,
            UploadedAt = now,
        };
    }
}

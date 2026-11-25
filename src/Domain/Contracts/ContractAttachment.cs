namespace BHMS_Backend.Domain.Contracts;

/// <summary>
/// One scan or photo of the signed Contract. The bytes live in private blob storage; this row holds
/// only where they are and what they are. The content type is the one the server detected, and the
/// file name is never kept. A Contract holds at most <see cref="MaxPerContract"/> files.
/// </summary>
public sealed class ContractAttachment : BaseEntity
{
    public const int MaxPerContract = 5;
    public const long MaxSize = 10 * 1024 * 1024;
    public const int ContentTypeMaxLength = 100;
    public const int BlobKeyMaxLength = 200;

    private ContractAttachment() { }

    public Guid ContractId { get; private set; }
    public string ContentType { get; private set; } = string.Empty;
    public long Size { get; private set; }
    public string BlobKey { get; private set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; private set; }

    public static ContractAttachment Create(
        Guid contractId,
        string contentType,
        long size,
        string blobKey,
        DateTimeOffset now
    )
    {
        if (contractId == Guid.Empty)
        {
            throw new ArgumentException("A Contract is required.", nameof(contractId));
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
        return new ContractAttachment
        {
            ContractId = contractId,
            ContentType = contentType,
            Size = size,
            BlobKey = blobKey,
            UploadedAt = now,
        };
    }
}

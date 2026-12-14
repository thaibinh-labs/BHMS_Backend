using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Infrastructure.Storage;

/// <summary>
/// Uploaded files in one bucket of an S3-compatible service. The operator creates the bucket as
/// private: not every such service lets a client set or read bucket access.
/// </summary>
public sealed class S3FileStore(IAmazonS3 client, ILogger<S3FileStore> logger) : FileStore(logger)
{
    // The SDK defaults target Amazon S3; other services may reject its extra checksums.
    public static AmazonS3Client CreateClient(S3FileStoreOptions options) =>
        new(
            new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey),
            new AmazonS3Config
            {
                ServiceURL = options.ServiceUrl,
                AuthenticationRegion = options.Region,
                ForcePathStyle = true,
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            }
        );

    public override async Task SaveAsync(
        string key,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default
    )
    {
        await client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = Services.FilesContainer,
                Key = key,
                InputStream = content,
                ContentType = contentType,
                AutoCloseStream = false,
                UseChunkEncoding = false,
            },
            cancellationToken
        );
    }

    public override async Task<Stream?> OpenReadAsync(
        string key,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var response = await client.GetObjectAsync(
                Services.FilesContainer,
                key,
                cancellationToken
            );

            return response.ResponseStream;
        }
        // Not any 404: a missing bucket or a wrong endpoint must fail.
        catch (AmazonS3Exception exception) when (exception.ErrorCode == "NoSuchKey")
        {
            return null;
        }
    }

    public override async Task DeleteAsync(
        string key,
        CancellationToken cancellationToken = default
    )
    {
        await client.DeleteObjectAsync(Services.FilesContainer, key, cancellationToken);
    }
}

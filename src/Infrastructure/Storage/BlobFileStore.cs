using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Infrastructure.Storage;

/// <summary>
/// Uploaded files in one private container. The container is created without public access on
/// first use, so a missing or empty emulator needs no manual setup.
/// </summary>
public sealed class BlobFileStore(BlobServiceClient service, ILogger<BlobFileStore> logger)
    : FileStore(logger)
{
    private readonly SemaphoreSlim _creating = new(1, 1);
    private BlobContainerClient? _container;

    public override async Task SaveAsync(
        string key,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default
    )
    {
        var container = await ContainerAsync(cancellationToken);
        await container
            .GetBlobClient(key)
            .UploadAsync(
                content,
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
                },
                cancellationToken
            );
    }

    public override async Task<Stream?> OpenReadAsync(
        string key,
        CancellationToken cancellationToken = default
    )
    {
        var container = await ContainerAsync(cancellationToken);
        try
        {
            return await container
                .GetBlobClient(key)
                .OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    public override async Task DeleteAsync(
        string key,
        CancellationToken cancellationToken = default
    )
    {
        var container = await ContainerAsync(cancellationToken);
        await container
            .GetBlobClient(key)
            .DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }

    private async Task<BlobContainerClient> ContainerAsync(CancellationToken cancellationToken)
    {
        if (_container is not null)
        {
            return _container;
        }
        await _creating.WaitAsync(cancellationToken);
        try
        {
            var container = service.GetBlobContainerClient(Services.FilesContainer);
            await container.CreateIfNotExistsAsync(
                PublicAccessType.None,
                cancellationToken: cancellationToken
            );
            _container = container;

            return container;
        }
        finally
        {
            _creating.Release();
        }
    }
}

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Infrastructure.Storage;

/// <summary>
/// Tenant files in one private blob container. The container is created without public access on
/// first use, so a missing or empty emulator needs no manual setup.
/// </summary>
public sealed class BlobTenantFileStore(
    BlobServiceClient service,
    ILogger<BlobTenantFileStore> logger
) : ITenantFileStore
{
    private readonly SemaphoreSlim _creating = new(1, 1);
    private BlobContainerClient? _container;

    public async Task SaveAsync(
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

    public async Task<Stream?> OpenReadAsync(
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

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var container = await ContainerAsync(cancellationToken);
        await container
            .GetBlobClient(key)
            .DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }

    public async Task DeleteAfterCommitAsync(
        IEnumerable<string> keys,
        CancellationToken cancellationToken = default
    )
    {
        foreach (var key in keys)
        {
            try
            {
                await DeleteAsync(key, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.TenantFileDeleteFailed(exception.GetType().Name);
            }
        }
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
            var container = service.GetBlobContainerClient(Services.TenantFilesContainer);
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

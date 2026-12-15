using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace BHMS_Backend.Infrastructure.Storage;

/// <summary>The behavior every file store shares, whatever service holds the bytes.</summary>
public abstract class FileStore(ILogger logger) : IFileStore
{
    public abstract Task SaveAsync(
        string key,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default
    );

    public abstract Task<Stream?> OpenReadAsync(
        string key,
        CancellationToken cancellationToken = default
    );

    public abstract Task DeleteAsync(string key, CancellationToken cancellationToken = default);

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
                logger.FileDeleteFailed(exception.GetType().Name);
            }
        }
    }
}

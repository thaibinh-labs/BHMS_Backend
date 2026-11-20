namespace BHMS_Backend.Application.Common.Interfaces;

/// <summary>
/// Private storage for uploaded files. Nothing here is public: bytes leave only through an API
/// route after its permission check. The caller chooses the key and should prefix it with its
/// module, such as <c>tenants/{id}/...</c>, so modules never collide.
/// </summary>
public interface IFileStore
{
    /// <summary>Writes the file under the key, replacing any file already there.</summary>
    Task SaveAsync(
        string key,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default
    );

    /// <summary>Opens the file, or returns null when the key holds none. The caller disposes it.</summary>
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Deletes the file. A key that holds none is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Best effort after a commit: the rows no longer point at these files, so a failure is logged
    /// and never thrown. It can leave an unreferenced file, never a row without its file.
    /// </summary>
    Task DeleteAfterCommitAsync(
        IEnumerable<string> keys,
        CancellationToken cancellationToken = default
    );
}

using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Application.Abstractions.Storage;

/// <summary>
/// Stores files by key. Storage that can't be reached is a failed result (<see cref="FileStorageErrors.Unavailable"/>),
/// while a cancelled call throws <see cref="OperationCanceledException"/>.
/// </summary>
public interface IFileStorage
{
    /// <summary>
    /// Saves the content from the stream's current position, replacing any file with the same key.
    /// The caller keeps ownership of the stream and disposes it.
    /// </summary>
    Task<Result> SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a file, or fails with <see cref="FileStorageErrors.NotFound"/>.
    /// The caller owns the returned file and disposes it: until then it holds a connection to the storage.
    /// Its content is still being downloaded, so reading it can throw if the connection drops.
    /// </summary>
    Task<Result<StoredFile>> OpenReadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a file. Succeeds when there is no file with this key, so a delete can be repeated safely.
    /// </summary>
    Task<Result> DeleteAsync(string key, CancellationToken cancellationToken = default);
}

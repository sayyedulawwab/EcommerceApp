using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Infrastructure.Storage;

// Used when Storage:Provider is empty, so the app can run before there is any storage account.
internal sealed class UnavailableFileStorage : IFileStorage
{
    public Task<Result> SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result.Failure(FileStorageErrors.Unavailable));
    }

    public Task<Result<StoredFile>> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result.Failure<StoredFile>(FileStorageErrors.Unavailable));
    }

    public Task<Result> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result.Failure(FileStorageErrors.Unavailable));
    }
}

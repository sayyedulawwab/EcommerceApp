using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.IntegrationTests.Infrastructure;

// Real file storage with a hook after each save, a save that can report a failure although it stored the file,
// and deletes that can be made to fail.
internal sealed class HookedFileStorage(IFileStorage inner) : IFileStorage
{
    public Func<Task> AfterSave { get; set; } = () => Task.CompletedTask;

    public Result? SaveResult { get; set; }

    public bool FailDeletes { get; set; }

    public async Task<Result> SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        Result result = await inner.SaveAsync(key, content, contentType, cancellationToken);

        await AfterSave();

        return SaveResult ?? result;
    }

    public Task<Result<StoredFile>> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        return inner.OpenReadAsync(key, cancellationToken);
    }

    public Task<Result> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        return FailDeletes
            ? Task.FromResult(Result.Failure(FileStorageErrors.Unavailable))
            : inner.DeleteAsync(key, cancellationToken);
    }
}

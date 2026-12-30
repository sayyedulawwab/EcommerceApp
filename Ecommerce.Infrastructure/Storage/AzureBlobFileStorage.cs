using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Storage;
internal sealed class AzureBlobFileStorage(
    BlobContainerClient container,
    IOptions<StorageOptions> options,
    ILogger<AzureBlobFileStorage> logger) : IFileStorage
{
    // Sending a whole file takes longer than the other calls: at 3 seconds a 5 MB file would need
    // 1.7 MB/s to the storage.
    private static readonly TimeSpan SaveTimeLimit = TimeSpan.FromSeconds(30);

    private readonly BlobContainerClient saveContainer = CreateContainerClient(options.Value.Azure, SaveTimeLimit);

    public static BlobContainerClient CreateContainerClient(AzureStorageOptions options)
    {
        return CreateContainerClient(options, TimeSpan.FromSeconds(3));
    }

    // The client's defaults (3 retries, 100 seconds for each try) would keep a request waiting for
    // minutes while storage is down. This gives up after two tries, each limited to networkTimeout.
    private static BlobContainerClient CreateContainerClient(AzureStorageOptions options, TimeSpan networkTimeout)
    {
        var clientOptions = new BlobClientOptions();

        clientOptions.Retry.MaxRetries = 1;
        clientOptions.Retry.Delay = TimeSpan.FromMilliseconds(500);
        clientOptions.Retry.NetworkTimeout = networkTimeout;

        return new BlobContainerClient(options.ConnectionString, options.Container, clientOptions);
    }

    public async Task<Result> SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        // With upload options and no conditions, an existing blob is overwritten.
        var uploadOptions = new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } };

        // One limit for the whole save, so storage that never answers doesn't get it twice.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(SaveTimeLimit);

        try
        {
            await saveContainer.GetBlobClient(key).UploadAsync(content, uploadOptions, limit.Token);

            return Result.Success();
        }
        catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
        {
            return Result.Failure(Unavailable(exception));
        }
    }

    public async Task<Result<StoredFile>> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            Response<BlobDownloadStreamingResult> response = await container.GetBlobClient(key)
                .DownloadStreamingAsync(cancellationToken: cancellationToken);

            return new StoredFile(response.Value.Content, response.Value.Details.ContentType);
        }
        // Only a missing blob. A missing container is a setup mistake and stays an exception.
        catch (RequestFailedException exception) when (exception.ErrorCode == BlobErrorCode.BlobNotFound)
        {
            return Result.Failure<StoredFile>(FileStorageErrors.NotFound);
        }
        catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
        {
            return Result.Failure<StoredFile>(Unavailable(exception));
        }
    }

    public async Task<Result> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            await container.GetBlobClient(key).DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken);

            return Result.Success();
        }
        catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
        {
            return Result.Failure(Unavailable(exception));
        }
    }

    // A cancelled request says nothing about the storage, so its exception is left to propagate.
    public static bool IsUnavailable(Exception exception, CancellationToken cancellationToken)
    {
        return !cancellationToken.IsCancellationRequested && IsTransient(exception);
    }

    // No answer, a timeout or a server-side error. Other answers, such as a wrong key (403), are
    // mistakes in the setup or the code: they stay exceptions, so they are not mistaken for an outage.
    private static bool IsTransient(Exception exception)
    {
        return exception switch
        {
            RequestFailedException failed => failed.Status is 0 or 408 or 429 or >= 500,
            // What the client throws when every try failed.
            AggregateException aggregate => aggregate.InnerExceptions.All(IsTransient),
            // The network timeout above, and a connection that broke.
            OperationCanceledException or IOException => true,
            _ => false
        };
    }

    private Error Unavailable(Exception exception)
    {
        logger.LogWarning(exception, "File storage is unavailable");

        return FileStorageErrors.Unavailable;
    }
}

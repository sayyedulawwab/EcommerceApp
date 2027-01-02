using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Storage;
internal sealed class S3FileStorage(
    IAmazonS3 client,
    IOptions<StorageOptions> options,
    ILogger<S3FileStorage> logger) : IFileStorage, IDisposable
{
    // Sending a whole file takes longer than the other calls: at 3 seconds a 5 MB file would need
    // 1.7 MB/s to the storage.
    private static readonly TimeSpan SaveTimeLimit = TimeSpan.FromSeconds(30);

    private readonly string bucket = options.Value.S3.Bucket!;

    private readonly AmazonS3Client saveClient = CreateClient(options.Value.S3, SaveTimeLimit);

    public static AmazonS3Client CreateClient(S3StorageOptions options)
    {
        return CreateClient(options, TimeSpan.FromSeconds(3));
    }

    // The client's defaults would keep a request waiting for minutes while storage is down. This gives up
    // after two tries, each limited to timeout.
    private static AmazonS3Client CreateClient(S3StorageOptions options, TimeSpan timeout)
    {
        var config = new AmazonS3Config
        {
            MaxErrorRetry = 1,
            Timeout = timeout
        };

        if (options.ServiceUrl is null)
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }
        else
        {
            // An emulator at its own address has no host name per bucket, so the bucket goes into the path.
            config.ServiceURL = options.ServiceUrl.AbsoluteUri;
            config.AuthenticationRegion = options.Region;
            config.ForcePathStyle = true;
        }

        return new AmazonS3Client(new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey), config);
    }

    public async Task<Result> SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        // An existing object is overwritten. The client would otherwise rewind the stream and close it.
        var request = new PutObjectRequest
        {
            BucketName = bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
            AutoResetStreamPosition = false
        };

        // One limit for the whole save, so storage that never answers doesn't get it twice.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(SaveTimeLimit);

        try
        {
            await saveClient.PutObjectAsync(request, limit.Token);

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
            GetObjectResponse response = await client.GetObjectAsync(bucket, key, cancellationToken);

            return new StoredFile(response.ResponseStream, response.Headers.ContentType);
        }
        // Only a missing object. A missing bucket is a setup mistake and stays an exception.
        catch (NoSuchKeyException)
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
            // S3 answers a missing key like a deleted one.
            await client.DeleteObjectAsync(bucket, key, cancellationToken);

            return Result.Success();
        }
        // Without the bucket there is no file either.
        catch (AmazonS3Exception exception) when (exception.ErrorCode == "NoSuchBucket")
        {
            return Result.Success();
        }
        catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
        {
            return Result.Failure(Unavailable(exception));
        }
    }

    public void Dispose()
    {
        saveClient.Dispose();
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
            // S3 answers 400 RequestTimeout when an upload stalls.
            AmazonServiceException failed => (int)failed.StatusCode is 0 or 408 or 429 or >= 500
                || failed.ErrorCode == "RequestTimeout",
            AggregateException aggregate => aggregate.InnerExceptions.All(IsTransient),
            // What the client throws when it can't connect, when the timeout above passes and when a
            // connection breaks.
            HttpRequestException or TimeoutException or OperationCanceledException or IOException => true,
            _ => false
        };
    }

    private Error Unavailable(Exception exception)
    {
        logger.LogWarning(exception, "File storage is unavailable");

        return FileStorageErrors.Unavailable;
    }
}

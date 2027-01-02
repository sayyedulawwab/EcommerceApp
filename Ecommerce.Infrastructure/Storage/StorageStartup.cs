using Amazon.S3;
using Amazon.S3.Model;
using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Storage;

// Runs once when the app starts. Storage that can't be reached doesn't stop the start: the API works
// without it. Another refusal in Development, such as a wrong key, does: it is a mistake in the setup.
internal sealed class StorageStartup(
    IOptions<StorageOptions> storageOptions,
    IHostEnvironment environment,
    IServiceProvider services,
    ILogger<StorageStartup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(storageOptions.Value.Provider))
        {
            logger.LogWarning("Storage:Provider is not set, so every file storage call answers unavailable");

            return;
        }

        // Development only, like the database migrations: a new Azurite volume has no container.
        // In other environments the container is created together with the storage account.
        if (!environment.IsDevelopment())
        {
            return;
        }

        if (storageOptions.Value.Provider == StorageOptions.AzureProvider)
        {
            await CreateContainerAsync(cancellationToken);
        }
        // An S3 emulator starts without the bucket too. A bucket on AWS is made by hand, by someone whose
        // key may do that: the app's key may not.
        else if (storageOptions.Value.S3.ServiceUrl is not null)
        {
            await CreateBucketAsync(cancellationToken);
        }
    }

    private async Task CreateContainerAsync(CancellationToken cancellationToken)
    {
        try
        {
            await services.GetRequiredService<BlobContainerClient>().CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (AzureBlobFileStorage.IsUnavailable(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Could not create the file storage container. Start the storage and restart the app");
        }
    }

    private async Task CreateBucketAsync(CancellationToken cancellationToken)
    {
        // The client can't tell the region from an emulator's address, and a bucket outside us-east-1 must name it.
        var request = new PutBucketRequest
        {
            BucketName = storageOptions.Value.S3.Bucket,
            BucketRegionName = storageOptions.Value.S3.Region
        };

        try
        {
            await services.GetRequiredService<IAmazonS3>().PutBucketAsync(request, cancellationToken);
        }
        catch (BucketAlreadyOwnedByYouException)
        {
            // Left from an earlier start.
        }
        catch (Exception exception) when (S3FileStorage.IsUnavailable(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Could not create the file storage bucket. Start the storage and restart the app");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

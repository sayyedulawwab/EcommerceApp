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

        try
        {
            await services.GetRequiredService<BlobContainerClient>().CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (AzureBlobFileStorage.IsUnavailable(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Could not create the file storage container. Start the storage and restart the app");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

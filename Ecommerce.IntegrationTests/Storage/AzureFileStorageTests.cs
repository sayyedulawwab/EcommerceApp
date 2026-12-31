using Azure;
using Azure.Storage.Blobs;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Storage;

// The factory's host stores files in Azurite.
public sealed class AzureFileStorageTests : FileStorageContractTests
{
    private readonly IntegrationTestFactory _factory;

    public AzureFileStorageTests(IntegrationTestFactory factory) : base(factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SaveAndOpenRead_ShouldThrow_WhenTheContainerDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // A container of its own, because the other tests need theirs.
        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Azure:Container"] = $"missing-{Guid.NewGuid()}" })));

        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        // The app created it at startup.
        await factory.Services.GetRequiredService<BlobContainerClient>().DeleteAsync(cancellationToken: TestContext.Current.CancellationToken);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        // Act
        async Task Save()
        {
            using var content = new MemoryStream([1, 2, 3]);

            await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);
        }

        Task OpenRead() => storage.OpenReadAsync("key", TestContext.Current.CancellationToken);

        // Assert: a mistake in the setup is not reported as a missing file or as an outage.
        await Assert.ThrowsAsync<RequestFailedException>(Save);
        await Assert.ThrowsAsync<RequestFailedException>(OpenRead);

        // Deleting still succeeds: the file isn't there, which is what the caller asked for.
        Result deleted = await storage.DeleteAsync("key", TestContext.Current.CancellationToken);

        Assert.True(deleted.IsSuccess);
    }
}

using Amazon.S3;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Storage;

// A host of each test's own stores files in Floci.
public sealed class S3FileStorageTests : FileStorageContractTests, IAsyncLifetime
{
    private readonly IntegrationTestFactory _factory;

    private WebApplicationFactory<Program> _host = default!;

    public S3FileStorageTests(IntegrationTestFactory factory) : base(factory)
    {
        _factory = factory;
    }

    protected override WebApplicationFactory<Program> Host => _host;

    public async ValueTask InitializeAsync()
    {
        _host = await CreateHostAsync(_factory.S3StorageSettings());
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task SaveAndOpenRead_ShouldThrow_WhenTheBucketDoesNotExist()
    {
        // Arrange
        Dictionary<string, string?> settings = _factory.S3StorageSettings();
        string bucket = $"missing-{Guid.NewGuid()}";
        settings["Storage:S3:Bucket"] = bucket;

        await using WebApplicationFactory<Program> factory = await CreateHostAsync(settings);

        // The app created it at startup.
        await factory.Services.GetRequiredService<IAmazonS3>().DeleteBucketAsync(bucket, TestContext.Current.CancellationToken);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        // Act
        async Task Save()
        {
            using var content = new MemoryStream([1, 2, 3]);

            await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);
        }

        Task OpenRead() => storage.OpenReadAsync("key", TestContext.Current.CancellationToken);

        // Assert: a mistake in the setup is not reported as a missing file or as an outage.
        await Assert.ThrowsAnyAsync<AmazonS3Exception>(Save);
        await Assert.ThrowsAnyAsync<AmazonS3Exception>(OpenRead);

        // Deleting still succeeds: the file isn't there, which is what the caller asked for.
        Result deleted = await storage.DeleteAsync("key", TestContext.Current.CancellationToken);

        Assert.True(deleted.IsSuccess);
    }

    [Fact]
    public async Task Startup_ShouldCreateTheBucketOnce_WhenTheRegionIsNotTheDefaultOne()
    {
        // Arrange
        Dictionary<string, string?> settings = _factory.S3StorageSettings();
        settings["Storage:S3:Bucket"] = $"region-{Guid.NewGuid()}";
        settings["Storage:S3:Region"] = "ap-south-1";

        // Act: the second host finds the bucket of the first.
        await using WebApplicationFactory<Program> first = await CreateHostAsync(settings);
        await using WebApplicationFactory<Program> second = await CreateHostAsync(settings);

        using var content = new MemoryStream([1, 2, 3]);

        Result saved = await second.Services.GetRequiredService<IFileStorage>()
            .SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(saved.IsSuccess);
    }

    private async Task<WebApplicationFactory<Program>> CreateHostAsync(Dictionary<string, string?> settings)
    {
        // Starting a host seeds development data when it finds no users. Start it on an empty database
        // (leftovers from other tests can collide with the seed), then reset to remove the seed.
        await _factory.ResetDatabaseAsync();

        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));

        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        return factory;
    }
}

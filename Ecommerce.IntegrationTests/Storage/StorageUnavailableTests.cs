using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Storage;

public sealed class StorageUnavailableTests
{
    private readonly IntegrationTestFactory _factory;

    public StorageUnavailableTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task StorageCalls_ShouldReturnUnavailableWithinSeconds_WhenNothingListens()
    {
        // Arrange
        // Nothing listens on port 1: the storage is stopped.
        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(port: 1);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        using var content = new MemoryStream([1, 2, 3]);

        // Act
        var stopwatch = Stopwatch.StartNew();

        Result saved = await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);
        TimeSpan saveTime = stopwatch.Elapsed;

        stopwatch.Restart();
        Result<StoredFile> opened = await storage.OpenReadAsync("key", TestContext.Current.CancellationToken);
        TimeSpan openTime = stopwatch.Elapsed;

        stopwatch.Restart();
        Result deleted = await storage.DeleteAsync("key", TestContext.Current.CancellationToken);
        TimeSpan deleteTime = stopwatch.Elapsed;

        // Assert
        Assert.Equal(FileStorageErrors.Unavailable, saved.Error);
        Assert.Equal(FileStorageErrors.Unavailable, opened.Error);
        Assert.Equal(FileStorageErrors.Unavailable, deleted.Error);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, saved.Error.Code);

        var limit = TimeSpan.FromSeconds(10);
        Assert.True(saveTime < limit && openTime < limit && deleteTime < limit, $"Took {saveTime}, {openTime}, {deleteTime}");
    }

    [Fact]
    public async Task OpenRead_ShouldReturnUnavailableWithinSeconds_WhenStorageNeverAnswers()
    {
        // Arrange
        // Connections are accepted by the operating system, and no request is ever answered.
        using var silentServer = new TcpListener(IPAddress.Loopback, 0);
        silentServer.Start();

        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(((IPEndPoint)silentServer.LocalEndpoint).Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        // Act
        var stopwatch = Stopwatch.StartNew();

        Result<StoredFile> opened = await storage.OpenReadAsync("key", TestContext.Current.CancellationToken);

        stopwatch.Stop();

        // Assert: two tries of 3 seconds each, and the delay between them.
        Assert.Equal(FileStorageErrors.Unavailable, opened.Error);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task OpenRead_ShouldThrowOperationCanceled_WhenTheCallIsCancelled()
    {
        // Arrange
        using var silentServer = new TcpListener(IPAddress.Loopback, 0);
        silentServer.Start();

        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(((IPEndPoint)silentServer.LocalEndpoint).Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(500));

        // Act
        Task OpenRead() => storage.OpenReadAsync("key", cancellation.Token);

        // Assert: a cancelled call is not reported as "unavailable".
        await Assert.ThrowsAnyAsync<OperationCanceledException>(OpenRead);
    }

    [Fact]
    public async Task GetHealth_ShouldReturnHealthy_WhenStorageIsDown()
    {
        // Arrange
        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(port: 1);

        using HttpClient anonymousClient = factory.CreateClient();

        // Act
        HttpResponseMessage response = await anonymousClient.GetAsync("/health", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // A started host whose storage is at this local port.
    private async Task<WebApplicationFactory<Program>> CreateFactoryAsync(int port)
    {
        // Starting a host seeds development data when it finds no users. Start it on an empty database
        // (leftovers from other tests can collide with the seed), then reset to remove the seed.
        await _factory.ResetDatabaseAsync();

        // Random, so no key is committed. It only has to be valid Base64: nothing checks the signature.
        string accountKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Azure:ConnectionString"] =
                    $"DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey={accountKey};BlobEndpoint=http://127.0.0.1:{port}/devstoreaccount1;"
            })));

        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        return factory;
    }
}

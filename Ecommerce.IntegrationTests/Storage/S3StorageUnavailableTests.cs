using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Amazon.S3;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Storage;

public sealed class S3StorageUnavailableTests
{
    private readonly IntegrationTestFactory _factory;

    public S3StorageUnavailableTests(IntegrationTestFactory factory)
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

        var limit = TimeSpan.FromSeconds(10);
        Assert.True(saveTime < limit && openTime < limit && deleteTime < limit, $"Took {saveTime}, {openTime}, {deleteTime}");
    }

    [Theory]
    [InlineData("500 Internal Server Error", "InternalError")]
    [InlineData("503 Slow Down", "SlowDown")]
    [InlineData("400 Bad Request", "RequestTimeout")]
    public async Task StorageCalls_ShouldReturnUnavailable_WhenStorageAnswersWithAPassingError(string status, string code)
    {
        // Arrange
        await using var server = new FakeS3Server(ErrorResponse(status, code));
        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(server.Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        using var content = new MemoryStream([1, 2, 3]);

        // Act
        Result saved = await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);
        Result<StoredFile> opened = await storage.OpenReadAsync("key", TestContext.Current.CancellationToken);
        Result deleted = await storage.DeleteAsync("key", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(FileStorageErrors.Unavailable, saved.Error);
        Assert.Equal(FileStorageErrors.Unavailable, opened.Error);
        Assert.Equal(FileStorageErrors.Unavailable, deleted.Error);
    }

    // Floci takes any key, so a server that refuses stands in for AWS here.
    [Fact]
    public async Task StorageCalls_ShouldThrow_WhenTheKeyIsRefused()
    {
        // Arrange
        await using var server = new FakeS3Server(ErrorResponse("403 Forbidden", "AccessDenied"));
        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(server.Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        // Act
        async Task Save()
        {
            using var content = new MemoryStream([1, 2, 3]);

            await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);
        }

        Task OpenRead() => storage.OpenReadAsync("key", TestContext.Current.CancellationToken);
        Task Delete() => storage.DeleteAsync("key", TestContext.Current.CancellationToken);

        // Assert
        await Assert.ThrowsAnyAsync<AmazonS3Exception>(Save);
        await Assert.ThrowsAnyAsync<AmazonS3Exception>(OpenRead);
        await Assert.ThrowsAnyAsync<AmazonS3Exception>(Delete);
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

        // Assert: two tries of 3 seconds each, and the delay between them. A third would take it past 9 seconds.
        Assert.Equal(FileStorageErrors.Unavailable, opened.Error);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(8), $"Took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task Save_ShouldSucceed_WhenStorageTakesLongerThanTheOtherCallsAllow()
    {
        // Arrange: a server that takes 4 seconds to accept a file.
        await using var server = new FakeS3Server(
            "HTTP/1.1 200 OK\r\nETag: \"1\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",
            delay: TimeSpan.FromSeconds(4));
        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(server.Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        using var content = new MemoryStream([1, 2, 3]);

        // Act
        Result saved = await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(saved.IsSuccess);
    }

    [Fact]
    public async Task OpenRead_ShouldReturnTheWholeFile_WhenItsContentComesLaterThanTheCallAllows()
    {
        // Arrange: the answer starts at once, and the content follows 4 seconds later.
        await using var server = new FakeS3Server(
            "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 4\r\nConnection: close\r\n\r\n",
            body: "late",
            delay: TimeSpan.FromSeconds(4));
        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(server.Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        // Act
        Result<StoredFile> opened = await storage.OpenReadAsync("key", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(opened.IsSuccess);

        await using StoredFile file = opened.Value;
        using var reader = new StreamReader(file.Content);

        Assert.Equal("late", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Save_ShouldReturnUnavailableAfterItsOneLimit_WhenStorageNeverAnswers()
    {
        // Arrange
        using var silentServer = new TcpListener(IPAddress.Loopback, 0);
        silentServer.Start();

        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(((IPEndPoint)silentServer.LocalEndpoint).Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        using var content = new MemoryStream([1, 2, 3]);

        // Act
        var stopwatch = Stopwatch.StartNew();

        Result saved = await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);

        stopwatch.Stop();

        // Assert: 30 seconds for the whole save, not for each of the two tries.
        Assert.Equal(FileStorageErrors.Unavailable, saved.Error);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(45), $"Took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task StorageCalls_ShouldThrowOperationCanceled_WhenTheCallIsCancelled()
    {
        // Arrange
        using var silentServer = new TcpListener(IPAddress.Loopback, 0);
        silentServer.Start();

        await using WebApplicationFactory<Program> factory = await CreateFactoryAsync(((IPEndPoint)silentServer.LocalEndpoint).Port);

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        // Act
        async Task Save()
        {
            using var content = new MemoryStream([1, 2, 3]);
            using CancellationTokenSource cancellation = CancellationAfterAMoment();

            await storage.SaveAsync("key", content, "text/plain", cancellation.Token);
        }

        async Task OpenRead()
        {
            using CancellationTokenSource cancellation = CancellationAfterAMoment();

            await storage.OpenReadAsync("key", cancellation.Token);
        }

        async Task Delete()
        {
            using CancellationTokenSource cancellation = CancellationAfterAMoment();

            await storage.DeleteAsync("key", cancellation.Token);
        }

        // Assert: a cancelled call is not reported as "unavailable".
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Save);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(OpenRead);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Delete);
    }

    private static CancellationTokenSource CancellationAfterAMoment()
    {
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(500));

        return cancellation;
    }

    private static string ErrorResponse(string status, string code)
    {
        string body = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>{code}</Code><Message>Refused</Message></Error>";

        return $"HTTP/1.1 {status}\r\nContent-Type: application/xml\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
    }

    // A started host whose storage is at this local port.
    private async Task<WebApplicationFactory<Program>> CreateFactoryAsync(int port)
    {
        // Starting a host seeds development data when it finds no users. Start it on an empty database
        // (leftovers from other tests can collide with the seed), then reset to remove the seed.
        await _factory.ResetDatabaseAsync();

        Dictionary<string, string?> settings = _factory.S3StorageSettings();
        settings["Storage:S3:ServiceUrl"] = $"http://127.0.0.1:{port}";

        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));

        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        return factory;
    }

    // Answers every request with the same response, except the one that creates the bucket when the app
    // starts. With a delay, the response waits for it, or only its body when one is given.
    private sealed class FakeS3Server : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _serving;

        public FakeS3Server(string response, string? body = null, TimeSpan delay = default)
        {
            _listener.Start();
            _serving = ServeAsync(response, body, delay);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();

            try
            {
                await _serving;
            }
            catch (OperationCanceledException)
            {
                // Stopped while waiting for the next request.
            }

            _listener.Dispose();
            _stop.Dispose();
        }

        private async Task ServeAsync(string response, string? body, TimeSpan delay)
        {
            byte[] buffer = new byte[4096];

            while (!_stop.IsCancellationRequested)
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                await using NetworkStream stream = client.GetStream();

                // The headers end with an empty line.
                var request = new StringBuilder();
                int read;

                while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal)
                    && (read = await stream.ReadAsync(buffer, _stop.Token)) > 0)
                {
                    request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                string headers = request.ToString();

                if (headers.StartsWith("PUT /test-files ", StringComparison.Ordinal)
                    || headers.StartsWith("PUT /test-files/ ", StringComparison.Ordinal))
                {
                    await WriteAsync(stream, "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                }
                else if (body is null)
                {
                    await Task.Delay(delay, _stop.Token);
                    await WriteAsync(stream, response);
                }
                else
                {
                    await WriteAsync(stream, response);
                    await Task.Delay(delay, _stop.Token);
                    await WriteAsync(stream, body);
                }

                // Closing with part of the request unread would reset the connection and lose the answer.
                client.Client.Shutdown(SocketShutdown.Send);

                await stream.CopyToAsync(Stream.Null, _stop.Token);
            }
        }

        private async Task WriteAsync(NetworkStream stream, string text)
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(text), _stop.Token);
        }
    }
}

using System.Text;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Storage;

// What every IFileStorage implementation must do. A class per provider runs these tests
// against a host set up for that provider.
public abstract class FileStorageContractTests
{
    private readonly IntegrationTestFactory _factory;

    protected FileStorageContractTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    // The host that stores files with the provider under test: the factory's own, unless a class sets up another.
    protected virtual WebApplicationFactory<Program> Host => _factory;

    private IFileStorage Storage => Host.Services.GetRequiredService<IFileStorage>();

    [Fact]
    public async Task OpenRead_ShouldReturnTheSavedBytesAndContentType_WhenTheFileWasSaved()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        string key = NewKey();

        // Every byte value, so an implementation that treats the content as text would fail.
        byte[] bytes = [.. Enumerable.Range(0, 256).Select(number => (byte)number)];

        // Act
        Result saved = await SaveAsync(key, bytes, "image/png");

        Result<StoredFile> opened = await Storage.OpenReadAsync(key, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(saved.IsSuccess);
        Assert.True(opened.IsSuccess);

        await using StoredFile file = opened.Value;

        Assert.Equal("image/png", file.ContentType);
        Assert.Equal(bytes, await ReadAllAsync(file.Content));
    }

    [Fact]
    public async Task Save_ShouldReplaceTheFile_WhenTheKeyAlreadyExists()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        string key = NewKey();

        await SaveAsync(key, Encoding.UTF8.GetBytes("the first version, the longer one"), "text/plain");

        // Act
        Result saved = await SaveAsync(key, Encoding.UTF8.GetBytes("second"), "text/csv");

        // Assert
        Assert.True(saved.IsSuccess);

        await using StoredFile file = (await Storage.OpenReadAsync(key, TestContext.Current.CancellationToken)).Value;

        Assert.Equal("text/csv", file.ContentType);
        Assert.Equal("second", Encoding.UTF8.GetString(await ReadAllAsync(file.Content)));
    }

    [Fact]
    public async Task OpenRead_ShouldReturnNotFound_WhenTheKeyDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        Result<StoredFile> opened = await Storage.OpenReadAsync(NewKey(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(FileStorageErrors.NotFound, opened.Error);
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheFile_WhenTheKeyExists()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        string key = NewKey();

        await SaveAsync(key, Encoding.UTF8.GetBytes("content"), "text/plain");

        // Act
        Result deleted = await Storage.DeleteAsync(key, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(deleted.IsSuccess);

        Result<StoredFile> opened = await Storage.OpenReadAsync(key, TestContext.Current.CancellationToken);

        Assert.Equal(FileStorageErrors.NotFound, opened.Error);
    }

    [Fact]
    public async Task Delete_ShouldSucceed_WhenTheKeyDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        Result deleted = await Storage.DeleteAsync(NewKey(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(deleted.IsSuccess);
    }

    // The storage is not reset between tests, so every test uses its own key.
    private static string NewKey() => $"tests/{Guid.NewGuid()}";

    private async Task<Result> SaveAsync(string key, byte[] bytes, string contentType)
    {
        using var content = new MemoryStream(bytes);

        return await Storage.SaveAsync(key, content, contentType, TestContext.Current.CancellationToken);
    }

    private static async Task<byte[]> ReadAllAsync(Stream content)
    {
        using var copy = new MemoryStream();

        await content.CopyToAsync(copy, TestContext.Current.CancellationToken);

        return copy.ToArray();
    }
}

using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.IntegrationTests.Storage;

public sealed class StorageStartupTests
{
    private readonly IntegrationTestFactory _factory;

    public StorageStartupTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Startup_ShouldWarnOnceAndAnswerUnavailable_WhenTheProviderIsNotSet(string? provider)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using var logs = new CapturingLoggerProvider();

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Provider"] = provider }));
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        });

        // Act
        factory.CreateClient().Dispose();

        IFileStorage storage = factory.Services.GetRequiredService<IFileStorage>();

        using var content = new MemoryStream([1, 2, 3]);

        Result saved = await storage.SaveAsync("key", content, "text/plain", TestContext.Current.CancellationToken);
        Result<StoredFile> opened = await storage.OpenReadAsync("key", TestContext.Current.CancellationToken);
        Result deleted = await storage.DeleteAsync("key", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(FileStorageErrors.Unavailable, saved.Error);
        Assert.Equal(FileStorageErrors.Unavailable, opened.Error);
        Assert.Equal(FileStorageErrors.Unavailable, deleted.Error);
        Assert.Single(logs.Entries, entry =>
            entry.Level == LogLevel.Warning && entry.Message.Contains("Storage:Provider", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Storage:Provider", "Azrue", "Storage:Provider")]
    [InlineData("Storage:Provider", "azure", "Storage:Provider")]
    [InlineData("Storage:Azure:ConnectionString", "", "Storage:Azure:ConnectionString")]
    [InlineData("Storage:Azure:Container", "", "Storage:Azure:Container")]
    public async Task Startup_ShouldFailNamingTheSetting_WhenTheStorageSettingsAreWrong(string setting, string value, string namedSetting)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { [setting] = value })));

        // Act
        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains(namedSetting, exception.Message, StringComparison.Ordinal);
    }
}

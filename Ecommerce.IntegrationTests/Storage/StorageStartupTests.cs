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

    [Theory]
    [InlineData("Storage:Provider", "s3", "Storage:Provider")]
    [InlineData("Storage:S3:Bucket", "", "Storage:S3:Bucket")]
    [InlineData("Storage:S3:Region", "", "Storage:S3:Region")]
    [InlineData("Storage:S3:AccessKeyId", "", "Storage:S3:AccessKeyId")]
    [InlineData("Storage:S3:SecretAccessKey", " ", "Storage:S3:SecretAccessKey")]
    [InlineData("Storage:S3:ServiceUrl", "localhost:4566", "Storage:S3:ServiceUrl")]
    [InlineData("Storage:S3:ServiceUrl", "ftp://localhost", "Storage:S3:ServiceUrl")]
    public async Task Startup_ShouldFailNamingTheSetting_WhenTheS3SettingsAreWrong(string setting, string value, string namedSetting)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Dictionary<string, string?> settings = _factory.S3StorageSettings();
        string secret = $"secret-{Guid.NewGuid()}";
        settings["Storage:S3:SecretAccessKey"] = secret;
        settings[setting] = value;

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings)));

        // Act
        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains(namedSetting, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFailNamingEveryMissingSetting_WhenS3HasNoSettings()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Provider"] = "S3" })));

        // Act
        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains("Storage:S3:Bucket", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Storage:S3:Region", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Storage:S3:AccessKeyId", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Storage:S3:SecretAccessKey", exception.Message, StringComparison.Ordinal);
    }

    // What the server's compose file passes when no storage variable is set.
    [Fact]
    public async Task Startup_ShouldAnswerUnavailable_WhenEveryStorageSettingIsEmpty()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Provider"] = "",
                ["Storage:S3:Bucket"] = "",
                ["Storage:S3:Region"] = "",
                ["Storage:S3:AccessKeyId"] = "",
                ["Storage:S3:SecretAccessKey"] = "",
                ["Storage:S3:ServiceUrl"] = ""
            })));

        // Act
        factory.CreateClient().Dispose();

        Result<StoredFile> opened = await factory.Services.GetRequiredService<IFileStorage>()
            .OpenReadAsync("key", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(FileStorageErrors.Unavailable, opened.Error);
    }
}

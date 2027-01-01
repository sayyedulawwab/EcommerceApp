using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ecommerce.IntegrationTests.Payments;

// No request is sent to any of these addresses.
public sealed class PaymentStartupTests
{
    private readonly IntegrationTestFactory _factory;

    public PaymentStartupTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("https://securepay.sslcommerz.com")]
    [InlineData("https://sandbox.sslcommerz.com.example.test")]
    [InlineData("https://sandbox.sslcommerz.co")]
    [InlineData("http://sandbox.sslcommerz.com")]
    [InlineData("https://sandbox.sslcommerz.com:8443")]
    [InlineData("https://user@sandbox.sslcommerz.com")]
    [InlineData("https://sandbox.sslcommerz.com@example.test")]
    [InlineData("sandbox.sslcommerz.com")]
    public async Task Startup_ShouldFail_WhenAStoreIsSetWithAnotherGatewayThanTheSandbox(string address)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        await using WebApplicationFactory<Program> factory = CreateFactory(
            ("SslCommerz:StoreId", "test-store"),
            ("SslCommerz:StorePassword", "not-a-password"),
            ("Payments:ShopUrl", PaymentHost.ShopUrl),
            ("SslCommerz:GatewayUrl", address));

        // Act
        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains("SslCommerz:GatewayUrl", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-password", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenAStoreIsSetWithoutTheShopsAddress()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        await using WebApplicationFactory<Program> factory = CreateFactory(
            ("SslCommerz:StoreId", "test-store"),
            ("SslCommerz:StorePassword", "not-a-password"));

        // Act
        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains("Payments:ShopUrl", exception.Message, StringComparison.Ordinal);
    }

    // The deploy files pass every unset variable as an empty text.
    [Theory]
    [InlineData("", "", false)]
    [InlineData("test-store", "", false)]
    [InlineData("test-store", "not-a-password", true)]
    public async Task Startup_ShouldSucceed_WhenTheOptionalSettingsAreEmpty(string storeId, string password, bool offered)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        await using WebApplicationFactory<Program> factory = CreateFactory(
            ("SslCommerz:StoreId", storeId),
            ("SslCommerz:StorePassword", password),
            ("SslCommerz:GatewayUrl", ""),
            ("Payments:ShopUrl", offered ? PaymentHost.ShopUrl : ""),
            ("Payments:MinimumAmountBdt", ""),
            ("Payments:MinimumAmountUsd", ""));

        // Act
        factory.CreateClient().Dispose();
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        // Assert
        Assert.Equal(offered, scope.ServiceProvider.GetRequiredService<IPaymentGateway>().IsAvailable);
    }

    private WebApplicationFactory<Program> CreateFactory(params (string Key, string Value)[] settings)
    {
        return _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value))));
    }
}

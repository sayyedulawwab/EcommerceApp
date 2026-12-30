using System.Net;
using System.Net.Http.Json;
using Ecommerce.Application.Shop.GetShopSettings;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ecommerce.IntegrationTests.Shop;

public sealed class GetShopSettingsTests
{
    private readonly IntegrationTestFactory _factory;

    public GetShopSettingsTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetShopSettings_ShouldReturnEveryMarket_WhenNotSignedIn()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/v1/shop/settings", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        List<MarketSettingsResponse>? markets = await response.Content.ReadFromJsonAsync<List<MarketSettingsResponse>>(TestContext.Current.CancellationToken);

        Assert.NotNull(markets);
        Assert.Equal(
            ["Bangladesh BDT 100 CashOnDelivery", "International USD 20 "],
            markets.Select(Describe));
    }

    [Fact]
    public async Task GetShopSettings_ShouldReturnTheConfiguredFees_WhenTheyAreChanged()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // A key in another case overrides the same setting, as an environment variable may.
        await using WebApplicationFactory<Program> factory = CreateFactory(
            ("Shop:DeliveryFees:BANGLADESH", "150.50"),
            ("Shop:DeliveryFees:International", "0"));

        using HttpClient client = factory.CreateClient();

        // Act
        List<MarketSettingsResponse>? markets = await client.GetFromJsonAsync<List<MarketSettingsResponse>>("/api/v1/shop/settings", TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(markets);
        Assert.Equal([150.50m, 0m], markets.Select(market => market.DeliveryFee));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("10.005")]
    [InlineData("free")]
    public async Task Startup_ShouldFail_WhenADeliveryFeeIsMissingNegativeOrTooPreciseOrNotANumber(string fee)
    {
        // Arrange
        // The new host seeds the database when it has no users, and the seed can collide with rows an earlier test left.
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = CreateFactory(("Shop:DeliveryFees:International", fee));

        // Act
        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains("Shop:DeliveryFees:International", exception.Message, StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> CreateFactory(params (string Key, string Value)[] settings)
    {
        return _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value))));
    }

    private static string Describe(MarketSettingsResponse market)
    {
        return $"{market.Market} {market.Currency} {market.DeliveryFee:0.##} {string.Join(",", market.PaymentMethods)}";
    }
}

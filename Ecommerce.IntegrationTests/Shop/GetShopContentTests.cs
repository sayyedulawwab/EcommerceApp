using System.Net;
using System.Net.Http.Json;
using Ecommerce.Application.Shop.GetShopContent;
using Ecommerce.IntegrationTests.Infrastructure;

namespace Ecommerce.IntegrationTests.Shop;

public sealed class GetShopContentTests
{
    private readonly IntegrationTestFactory _factory;

    public GetShopContentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetShopContent_ShouldReturnTheSampleContent_WhenNotSignedIn()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/v1/shop/content", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ShopContentResponse? content = await response.Content.ReadFromJsonAsync<ShopContentResponse>(TestContext.Current.CancellationToken);

        Assert.NotNull(content);
        Assert.Equal("Bondor", content.Name);
        Assert.Equal("Good things for the rooms you live in", content.Headline);
        Assert.NotEmpty(content.FooterText);
        Assert.StartsWith("# About Bondor\n\n", content.AboutPage, StringComparison.Ordinal);
        Assert.StartsWith("# Delivery\n\n", content.DeliveryPage, StringComparison.Ordinal);
        Assert.StartsWith("# Returns and cancellations\n\n", content.ReturnsPage, StringComparison.Ordinal);
        Assert.NotEqual(0u, content.Version);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

public sealed class GetProductTests
{
    private readonly IntegrationTestFactory _factory;

    public GetProductTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetProduct_ShouldReturnNoPrices_WhenTheNewColumnsAreNull()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);
        await _factory.ExecuteScopeAsync(sp =>
            ProductData.ClearNewPricesAsync(sp.GetRequiredService<ApplicationDbContext>(), keyboard.Id));

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/products/{keyboard.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ProductResponse? product = await response.Content.ReadFromJsonAsync<ProductResponse>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(product);
        Assert.Null(product.PriceBdt);
        Assert.Null(product.PriceUsd);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetProduct_ShouldReturnThePrices_WhenTheOldColumnsAreNull(bool currencyIsNullToo)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);
        await _factory.ExecuteScopeAsync(sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            return currencyIsNullToo
                ? ProductData.ClearOldPricesAsync(db, keyboard.Id)
                : ProductData.ClearOldAmountAsync(db, keyboard.Id);
        });

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/products/{keyboard.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ProductResponse? product = await response.Content.ReadFromJsonAsync<ProductResponse>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(product);
        Assert.Null(product.PriceBdt);
        Assert.Equal(100m, product.PriceUsd);
    }

    [Fact]
    public async Task GetProduct_ShouldReturnNoSpecifications_WhenThePreviousReleaseAddedTheProduct()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        var id = ProductId.New();

        await SeedAsync(category);
        await _factory.ExecuteScopeAsync(sp =>
            ProductData.InsertWithoutSpecificationsAsync(sp.GetRequiredService<ApplicationDbContext>(), id, category.Id));

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/products/{id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        JsonElement product = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("[]", product.GetProperty("specifications").GetRawText());
    }

    private Task SeedAsync(params object[] entities)
    {
        return _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.AddRange(entities);
            await db.SaveChangesAsync();
        });
    }
}

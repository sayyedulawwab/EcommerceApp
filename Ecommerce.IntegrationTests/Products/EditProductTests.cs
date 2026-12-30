using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ecommerce.API.Controllers.Products;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

public sealed class EditProductTests
{
    private readonly IntegrationTestFactory _factory;

    public EditProductTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task EditProduct_ShouldUpdateTheProduct_WhenRequestIsValid()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal("Wireless Keyboard", saved.Name.Value);
        Assert.NotNull(saved.Prices);
        Assert.Equal(120m, saved.Prices.Usd);
        Assert.Equal(5, saved.Quantity);
        Assert.NotNull(saved.UpdatedOnUtc);
    }

    [Theory]
    [InlineData(1500, 20, 1500, "BDT")]
    [InlineData(1500, null, 1500, "BDT")]
    [InlineData(null, 20, 20, "USD")]
    public async Task EditProduct_ShouldSaveBothColumnSets_WhenThePricesChange(int? priceBdt, int? priceUsd, int oldAmount, string oldCurrency)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Both prices first, so the second edit has to empty the column it sends as null.
        await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value) with { PriceBdt = 9000m, PriceUsd = 90m }, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value) with { PriceBdt = priceBdt, PriceUsd = priceUsd, ExpectedQuantity = 5 }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.NotNull(saved.Prices);
        Assert.Equal(priceBdt, saved.Prices.Bdt);
        Assert.Equal(priceUsd, saved.Prices.Usd);
        Assert.Equal(oldAmount, saved.PriceAmount);
        Assert.Equal(oldCurrency, saved.PriceCurrency?.Code);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0d, 20d)]
    [InlineData(1500d, -1d)]
    [InlineData(10.005d, null)]
    [InlineData(null, 0.001d)]
    public async Task EditProduct_ShouldReturnBadRequestAndKeepThePrices_WhenThePricesAreInvalid(double? priceBdt, double? priceUsd)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value) with { PriceBdt = (decimal?)priceBdt, PriceUsd = (decimal?)priceUsd }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.NotNull(saved.Prices);
        Assert.Null(saved.Prices.Bdt);
        Assert.Equal(100m, saved.Prices.Usd);
        Assert.Equal(100m, saved.PriceAmount);
    }

    [Theory]
    [InlineData("priceBdt")]
    [InlineData("priceUsd")]
    public async Task EditProduct_ShouldReturnBadRequestAndKeepThePrices_WhenAPriceFieldIsLeftOut(string field)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        JsonObject body = JsonSerializer.SerializeToNode(CreateRequest(category.Id.Value), JsonSerializerOptions.Web)!.AsObject();
        Assert.True(body.Remove(field));

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", body, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal("Mechanical Keyboard", saved.Name.Value);
        Assert.Equal(100m, saved.Prices?.Usd);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnConflictAndKeepTheProduct_WhenTheStockIsNotTheExpectedOne()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value) with { ExpectedQuantity = 12 }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Product.StockChanged", problem.Extensions["code"]?.ToString());

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal("Mechanical Keyboard", saved.Name.Value);
        Assert.Equal(100m, saved.Prices?.Usd);
        Assert.Null(saved.Prices?.Bdt);
        Assert.Equal(10, saved.Quantity);
        Assert.Null(saved.UpdatedOnUtc);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnBadRequest_WhenTheExpectedStockIsLeftOut()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        JsonObject body = JsonSerializer.SerializeToNode(CreateRequest(category.Id.Value), JsonSerializerOptions.Web)!.AsObject();
        Assert.True(body.Remove("expectedQuantity"));

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", body, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal("Mechanical Keyboard", saved.Name.Value);
        Assert.Equal(10, saved.Quantity);
    }

    [Fact]
    public async Task EditProduct_ShouldSetThePrices_WhenTheProductHasNoneInTheNewColumns()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);
        await _factory.ExecuteScopeAsync(sp =>
            ProductData.ClearNewPricesAsync(sp.GetRequiredService<ApplicationDbContext>(), keyboard.Id));

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(120m, saved.Prices?.Usd);
        Assert.Equal(120m, saved.PriceAmount);
    }

    [Fact]
    public async Task EditProduct_ShouldFillTheOldColumnsAgain_WhenTheyAreNull()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);
        await _factory.ExecuteScopeAsync(sp =>
            ProductData.ClearOldPricesAsync(sp.GetRequiredService<ApplicationDbContext>(), keyboard.Id));

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(120m, saved.PriceAmount);
        Assert.Equal("USD", saved.PriceCurrency?.Code);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnBadRequest_WhenThePriceIsNotPositive()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(category.Id.Value) with { PriceUsd = 0 }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Validation.General", problem.Extensions["code"]?.ToString());

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(100m, saved.Prices?.Usd);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnNotFound_WhenTheProductDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{Guid.NewGuid()}", CreateRequest(category.Id.Value), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnNotFoundAndKeepTheProduct_WhenTheCategoryDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", CreateRequest(Guid.NewGuid()), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Category.NotFound", problem.Extensions["code"]?.ToString());

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(category.Id, saved.CategoryId);
        Assert.Equal(100m, saved.Prices?.Usd);
    }

    [Fact]
    public async Task EditProduct_ShouldSaveTheSpecifications_WhenOnlyOneValueInTheListChanges()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, specifications: ColourAndSize("Red"));

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        EditProductRequest request = CreateRequest(category.Id.Value) with
        {
            Specifications = [new ProductSpecificationRequest("Colour", "Blue"), new ProductSpecificationRequest("Size", "Full")]
        };

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(ColourAndSize("Blue"), saved.Specifications);
    }

    [Fact]
    public async Task EditProduct_ShouldEmptyTheSpecifications_WhenTheListIsLeftOut()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, specifications: ColourAndSize("Red"));

        await SeedAsync(category, keyboard);

        JsonObject body = JsonSerializer.SerializeToNode(CreateRequest(category.Id.Value), JsonSerializerOptions.Web)!.AsObject();
        Assert.True(body.Remove("specifications"));

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", body, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Empty(saved.Specifications);
    }

    [Fact]
    public async Task EditProduct_ShouldReturnBadRequestAndKeepTheSpecifications_WhenAnItemIsNull()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, specifications: ColourAndSize("Red"));

        await SeedAsync(category, keyboard);

        using HttpClient adminClient = _factory.CreateAdminClient();

        EditProductRequest request = CreateRequest(category.Id.Value) with { Specifications = [null!] };

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{keyboard.Id.Value}", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(ColourAndSize("Red"), saved.Specifications);
    }

    // The API always gives a product a new list, which EF Core would notice anyway. This changes the loaded list
    // itself, which only a value comparer that looks at the items notices.
    [Fact]
    public async Task EditProduct_ShouldSaveTheSpecifications_WhenTheLoadedListIsChangedInPlace()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m, specifications: ColourAndSize("Red"));

        await SeedAsync(category, keyboard);

        // Act
        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            Product product = await db.Set<Product>().SingleAsync(p => p.Id == keyboard.Id);

            List<ProductSpecification> loaded = Assert.IsType<List<ProductSpecification>>(product.Specifications);
            loaded[0] = ProductSpecification.Create("Colour", "Blue").Value;

            await db.SaveChangesAsync();
        });

        // Assert
        Product saved = await FindAsync(keyboard.Id);

        Assert.Equal(ColourAndSize("Blue"), saved.Specifications);
    }

    private static List<ProductSpecification> ColourAndSize(string colour)
    {
        return
        [
            ProductSpecification.Create("Colour", colour).Value,
            ProductSpecification.Create("Size", "Full").Value
        ];
    }

    private static EditProductRequest CreateRequest(Guid categoryId)
    {
        return new EditProductRequest
        {
            Name = "Wireless Keyboard",
            Description = "Low-profile wireless keyboard",
            PriceBdt = null,
            PriceUsd = 120m,
            Quantity = 5,
            // The stock ProductData.CreateProduct seeds.
            ExpectedQuantity = 10,
            CategoryId = categoryId
        };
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

    private Task<Product> FindAsync(ProductId id)
    {
        return _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AsNoTracking().SingleAsync(p => p.Id == id));
    }
}

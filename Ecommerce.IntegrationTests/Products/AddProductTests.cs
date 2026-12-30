using System.Text.Json;
using System.Text.Json.Nodes;
using Ecommerce.API.Controllers.Products;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Products;
using Ecommerce.Application.Products.GetProductById;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Infrastructure;
using Ecommerce.Infrastructure.Data;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http.Json;

namespace Ecommerce.IntegrationTests.Products;

public sealed class AddProductTests
{
    private readonly IntegrationTestFactory _factory;

    public AddProductTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AddProduct_ShouldCreateProduct_WhenRequestIsValid()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db =
                sp.GetRequiredService<ApplicationDbContext>();

            db.Add(category);

            await db.SaveChangesAsync();
        });

        AddProductRequest request =
            ProductData.Create(category.Id.Value);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response =
            await adminClient.PostAsJsonAsync(
                "/api/v1/products",
                request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Product? product =
            await _factory.ExecuteScopeAsync(async sp =>
            {
                ApplicationDbContext db =
                    sp.GetRequiredService<ApplicationDbContext>();

                ProductName productName = ProductName.Create(request.Name).Value;

                return await db.Set<Product>()
                    .FirstOrDefaultAsync(p =>
                        p.Name == productName);
            });

        Assert.NotNull(product);

        Assert.Equal(request.Name, product.Name.Value);
        Assert.Equal(request.Description, product.Description.Value);
        Assert.NotNull(product.Prices);
        Assert.Equal(request.PriceBdt, product.Prices.Bdt);
        Assert.Equal(request.PriceUsd, product.Prices.Usd);
        // The old columns, for the previous release: the BDT price wins.
        Assert.Equal(request.PriceBdt, product.PriceAmount);
        Assert.Equal(Currency.Bdt, product.PriceCurrency);
        Assert.Equal(request.Quantity, product.Quantity);
        Assert.Equal(category.Id, product.CategoryId);
    }

    [Fact]
    public async Task AddProduct_ShouldReturnTheSpecificationsInOrderAndTrimmed_WhenTheyAreSent()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        AddProductRequest request = ProductData.Create(category.Id.Value) with
        {
            Specifications =
            [
                new ProductSpecificationRequest("  Wattage ", " 2200 W  "),
                new ProductSpecificationRequest("Capacity", "1.7 L"),
                new ProductSpecificationRequest("রং", "লাল ৳100"),
                new ProductSpecificationRequest("Note \"A\"", "C:\\temp 100% 'ok' _x")
            ]
        };

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Product product = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AsNoTracking().SingleAsync());

        ProductDetailResponse? saved = await adminClient.GetFromJsonAsync<ProductDetailResponse>($"/api/v1/products/{product.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(saved);
        (string, string)[] expected =
        [
            ("Wattage", "2200 W"),
            ("Capacity", "1.7 L"),
            ("রং", "লাল ৳100"),
            ("Note \"A\"", "C:\\temp 100% 'ok' _x")
        ];
        Assert.Equal(expected, saved.Specifications.Select(specification => (specification.Name, specification.Value)));

        // The stored JSON uses "name" and "value" with the exact text, so a containment search finds it.
        string wanted = JsonSerializer.Serialize(
            new[] { new { name = "রং", value = "লাল ৳100" }, new { name = "Note \"A\"", value = "C:\\temp 100% 'ok' _x" } });

        int found = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Database
                .SqlQuery<int>($"SELECT COUNT(*)::int AS \"Value\" FROM products WHERE specifications @> {wanted}::jsonb")
                .SingleAsync());

        Assert.Equal(1, found);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "specifications": null }""")]
    public async Task AddProduct_ShouldSaveNoSpecifications_WhenTheListIsLeftOutOrNull(string? change)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        JsonObject body = JsonSerializer.SerializeToNode(ProductData.Create(category.Id.Value), JsonSerializerOptions.Web)!.AsObject();
        Assert.True(body.Remove("specifications"));

        if (change is not null)
        {
            body["specifications"] = JsonNode.Parse(change)!["specifications"]?.DeepClone();
        }

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", body, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Product product = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AsNoTracking().SingleAsync());

        Assert.Empty(product.Specifications);
    }

    [Theory]
    [InlineData("""[{ "name": "Ratio:", "value": "16" }]""", "Specifications[0].Name")]
    [InlineData("""[{ "name": "A name that is one character too long xyz", "value": "Red" }]""", "Specifications[0].Name")]
    [InlineData("""[{ "name": "Colour", "value": "  " }]""", "Specifications[0].Value")]
    [InlineData("""[{ "name": "Colour", "value": "Red" }, { "name": "colour", "value": "Blue" }]""", "Specifications")]
    [InlineData("""[{ "name": "Colour", "value": "Red" }, null]""", "Specifications[1]")]
    [InlineData("""[{ "name": "Col\u0000our", "value": "Red" }]""", "Specifications[0].Name")]
    [InlineData("""[{ "name": "Colour", "value": "Re\u0000d" }]""", "Specifications[0].Value")]
    [InlineData("""[{ "value": "Red" }]""", "Specifications[0].Name")]
    [InlineData("""[{ "name": "Colour", "value": null }]""", "Specifications[0].Value")]
    [InlineData("""[{ "name": "Colour", "value": 5 }]""", "Specifications[0].Value")]
    public async Task AddProduct_ShouldReturnBadRequest_WhenASpecificationIsInvalid(string specifications, string field)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        JsonObject body = JsonSerializer.SerializeToNode(ProductData.Create(category.Id.Value), JsonSerializerOptions.Web)!.AsObject();
        body["specifications"] = JsonNode.Parse(specifications);

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", body, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Validation.General", problem.GetProperty("code").GetString());
        Assert.Contains(field, problem.GetProperty("errors").EnumerateArray().Select(error => error.GetProperty("code").GetString()));

        bool anyProduct = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync());

        Assert.False(anyProduct);
    }

    [Fact]
    public async Task AddProduct_ShouldReturnBadRequest_WhenThereAreTwentyOneSpecifications()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        AddProductRequest request = ProductData.Create() with
        {
            Specifications = [.. Enumerable.Range(1, 21).Select(number => new ProductSpecificationRequest($"Name {number}", "Value"))]
        };

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(1500, null, 1500, "BDT")]
    [InlineData(null, 20, 20, "USD")]
    public async Task AddProduct_ShouldSaveTheOtherPriceAsNull_WhenOnlyOneIsSet(int? priceBdt, int? priceUsd, int oldAmount, string oldCurrency)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        AddProductRequest request = ProductData.Create(category.Id.Value) with { PriceBdt = priceBdt, PriceUsd = priceUsd };

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Product product = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AsNoTracking().SingleAsync());

        Assert.NotNull(product.Prices);
        Assert.Equal(priceBdt, product.Prices.Bdt);
        Assert.Equal(priceUsd, product.Prices.Usd);
        Assert.Equal(oldAmount, product.PriceAmount);
        Assert.Equal(oldCurrency, product.PriceCurrency?.Code);

        ProductResponse? saved = await adminClient.GetFromJsonAsync<ProductResponse>($"/api/v1/products/{product.Id.Value}", cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(saved);
        Assert.Equal(priceBdt, saved.PriceBdt);
        Assert.Equal(priceUsd, saved.PriceUsd);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0d, 20d)]
    [InlineData(1500d, -1d)]
    [InlineData(10.005d, null)]
    [InlineData(null, 0.001d)]
    public async Task AddProduct_ShouldReturnBadRequest_WhenThePricesAreInvalid(double? priceBdt, double? priceUsd)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        AddProductRequest request = ProductData.Create(category.Id.Value) with { PriceBdt = (decimal?)priceBdt, PriceUsd = (decimal?)priceUsd };

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", request, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Validation.General", problem.Extensions["code"]?.ToString());

        bool anyProduct = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync());

        Assert.False(anyProduct);
    }

    [Theory]
    [InlineData("priceBdt")]
    [InlineData("priceUsd")]
    public async Task AddProduct_ShouldReturnBadRequest_WhenAPriceFieldIsLeftOut(string field)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        JsonObject body = JsonSerializer.SerializeToNode(ProductData.Create(category.Id.Value), JsonSerializerOptions.Web)!.AsObject();
        Assert.True(body.Remove(field));

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", body, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        bool anyProduct = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync());

        Assert.False(anyProduct);
    }

    [Fact]
    public async Task AddProduct_ShouldReturnNotFound_WhenTheCategoryDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", ProductData.Create(Guid.NewGuid()), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Category.NotFound", problem.Extensions["code"]?.ToString());

        bool anyProduct = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync());

        Assert.False(anyProduct);
    }

    [Fact]
    public async Task AddProduct_ShouldReturnForbidden_WhenTheUserIsNotAnAdmin()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient customerClient = _factory.CreateClientForUser(Guid.NewGuid());

        // Act
        HttpResponseMessage response = await customerClient.PostAsJsonAsync("/api/v1/products", ProductData.Create(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AddProduct_ShouldReturnBadRequest_WhenTheNameIsEmpty()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", ProductData.Create() with { Name = "" }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Validation.General", problem.Extensions["code"]?.ToString());

        bool anyProduct = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync());

        Assert.False(anyProduct);
    }

    [Fact]
    public async Task AddProduct_ShouldCreateProductAndLogWarning_WhenTheCacheCannotBeCleared()
    {
        // Arrange
        // Starting the extra host seeds development data when it finds no users. Start it on an empty
        // database (leftovers from other tests can collide with the seed), then reset to remove the seed.
        await _factory.ResetDatabaseAsync();

        using var logs = new CapturingLoggerProvider();

        await using WebApplicationFactory<Program> factoryWithBrokenCache = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<HybridCache>();
                services.AddSingleton<HybridCache, FailingHybridCache>();
            });
        });

        using HttpClient adminClient = factoryWithBrokenCache.CreateClient();

        adminClient.DefaultRequestHeaders.Authorization = new("Test");
        adminClient.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Roles.Admin);

        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await _factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
            db.Add(category);
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage response = await adminClient.PostAsJsonAsync("/api/v1/products", ProductData.Create(category.Id.Value), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        bool productSaved = await _factory.ExecuteScopeAsync(sp =>
            sp.GetRequiredService<ApplicationDbContext>().Set<Product>().AnyAsync());

        Assert.True(productSaved);
        Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("could not clear", StringComparison.Ordinal));
    }
}

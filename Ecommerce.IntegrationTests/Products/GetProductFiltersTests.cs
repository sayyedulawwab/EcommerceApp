using System.Net;
using System.Net.Http.Json;
using Ecommerce.API.Controllers.Products;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Products.GetProductFilters;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

public sealed class GetProductFiltersTests
{
    private readonly IntegrationTestFactory _factory;

    public GetProductFiltersTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetProductFilters_ShouldCountTheProductsOfEachValue_InTheCategoryOnly()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Category other = CategoryData.Create("Other", "OTH");

        await SeedAsync(category, other);
        await SeedAsync(
            Product(category, ("Colour", "Red"), ("Capacity", "1.7 L")),
            Product(category, ("Colour", "Blue"), ("Capacity", "1.7 L")),
            Product(category, ("Colour", "Blue")),
            Product(category),
            Product(other, ("Colour", "Red"), ("Size", "Large")));

        using HttpClient client = _factory.CreateClient();

        // Act
        List<ProductFilterResponse> filters = await GetAsync(client, category.Id.Value);

        // Assert: Colour is used by three products and Capacity by two.
        Assert.Equal(["Colour: Blue 2, Red 1", "Capacity: 1.7 L 2"], Describe(filters));
    }

    [Theory]
    [InlineData("", "Colour: Green 3, Blue 1, Red 1")]
    [InlineData("&market=Bangladesh", "Colour: Blue 1, Green 1, Red 1")]
    [InlineData("&market=International", "Colour: Green 2")]
    public async Task GetProductFilters_ShouldCountOnlyWhatIsSoldInTheMarket(string marketQuery, string expected)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProduct(category.Id, currencyCode: "BDT", specifications: ProductData.Specifications(("Colour", "Red"))),
            ProductData.CreateProduct(category.Id, currencyCode: "BDT", specifications: ProductData.Specifications(("Colour", "Blue"))),
            ProductData.CreateProduct(category.Id, currencyCode: "BDT", specifications: ProductData.Specifications(("Colour", "Green"))),
            ProductData.CreateProduct(category.Id, currencyCode: "USD", specifications: ProductData.Specifications(("Colour", "Green"))),
            ProductData.CreateProduct(category.Id, currencyCode: "USD", specifications: ProductData.Specifications(("Colour", "Green"))));

        using HttpClient client = _factory.CreateClient();

        // Fills the cache for every market first, so one market's answer can't be served for another.
        await GetAsync(client, category.Id.Value);
        await GetAsync(client, category.Id.Value, "&market=Bangladesh");
        await GetAsync(client, category.Id.Value, "&market=International");

        // Act
        List<ProductFilterResponse> filters = await GetAsync(client, category.Id.Value, marketQuery);

        // Assert
        Assert.Equal([expected], Describe(filters));
    }

    [Fact]
    public async Task GetProductFilters_ShouldOrderEqualCountsByCodePoint()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            Product(category, ("b", "b"), ("a", "1")),
            Product(category, ("b", "a"), ("a", "1")),
            Product(category, ("b", "B")),
            Product(category, ("B", "1")),
            Product(category, ("B", "1")));

        using HttpClient client = _factory.CreateClient();

        // Act
        List<ProductFilterResponse> filters = await GetAsync(client, category.Id.Value);

        // Assert: upper case comes before lower case, whatever the server's collation.
        Assert.Equal(["b: B 1, a 1, b 1", "B: 1 2", "a: 1 2"], Describe(filters));
    }

    [Fact]
    public async Task GetProductFilters_ShouldReturnTheMostUsedNamesAndValues_WhenThereAreTooMany()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        // Values v01 to v21 of one name, v21 on two products.
        List<Product> products = [.. Enumerable.Range(1, 21).Select(number => Product(category, ("Size", $"v{number:D2}")))];
        products.Add(Product(category, ("Size", "v21")));
        // Nine more names on one product, and the last of them on a second one.
        products.Add(Product(category, [.. Enumerable.Range(1, 9).Select(number => ($"n{number}", "x"))]));
        products.Add(Product(category, ("n9", "x")));

        await SeedAsync(category);
        await SeedAsync([.. products]);

        using HttpClient client = _factory.CreateClient();

        // Act
        List<ProductFilterResponse> filters = await GetAsync(client, category.Id.Value);

        // Assert
        Assert.Equal(["Size", "n9", "n1", "n2", "n3", "n4", "n5", "n6"], filters.Select(filter => filter.Name));
        Assert.Equal(
            ["v21", .. Enumerable.Range(1, 19).Select(number => $"v{number:D2}")],
            filters[0].Values.Select(value => value.Value));
    }

    [Fact]
    public async Task GetProductFilters_ShouldServeTheCachedAnswer_UntilAProductIsChangedThroughTheApi()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product kettle = Product(category, ("Colour", "Red"));

        await SeedAsync(category, kettle);

        using HttpClient client = _factory.CreateClient();
        using HttpClient adminClient = _factory.CreateAdminClient();

        await GetAsync(client, category.Id.Value);

        // This row skips the handlers, so nothing removes the cached answer.
        await SeedAsync(Product(category, ("Colour", "Red")));

        List<ProductFilterResponse> cached = await GetAsync(client, category.Id.Value);

        var edit = new EditProductRequest
        {
            Name = "Kettle",
            Description = "A kettle",
            PriceBdt = 100m,
            PriceUsd = null,
            Quantity = 1,
            ExpectedQuantity = kettle.Quantity,
            CategoryId = category.Id.Value,
            Specifications = [new ProductSpecificationRequest("Colour", "Blue")]
        };

        // Act
        HttpResponseMessage response = await adminClient.PutAsJsonAsync($"/api/v1/products/{kettle.Id.Value}", edit, cancellationToken: TestContext.Current.CancellationToken);

        List<ProductFilterResponse> afterEdit = await GetAsync(client, category.Id.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Colour: Red 1"], Describe(cached));
        Assert.Equal(["Colour: Blue 1, Red 1"], Describe(afterEdit));
    }

    [Fact]
    public async Task GetProductFilters_ShouldReturnAnEmptyList_WhenTheCategoryDoesNotExist()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        List<ProductFilterResponse> filters = await GetAsync(client, Guid.NewGuid());

        // Assert
        Assert.Empty(filters);
    }

    [Fact]
    public async Task GetProductFilters_ShouldReturnBadRequest_WhenTheCategoryIsMissing()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/v1/products/filters", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem?.Errors);
        Assert.Equal("CategoryId", Assert.Single(problem.Errors).Code);
    }

    private static Product Product(Category category, params (string Name, string Value)[] specifications)
    {
        return ProductData.CreateProduct(category.Id, specifications: ProductData.Specifications(specifications));
    }

    // One line per name, so an assert shows the names, the values, the counts and their order.
    private static IEnumerable<string> Describe(List<ProductFilterResponse> filters)
    {
        return filters.Select(filter => $"{filter.Name}: {string.Join(", ", filter.Values.Select(value => $"{value.Value} {value.Count}"))}");
    }

    private static async Task<List<ProductFilterResponse>> GetAsync(HttpClient client, Guid categoryId, string query = "")
    {
        List<ProductFilterResponse>? filters = await client.GetFromJsonAsync<List<ProductFilterResponse>>($"/api/v1/products/filters?categoryId={categoryId}{query}", cancellationToken: TestContext.Current.CancellationToken);

        return filters!;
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

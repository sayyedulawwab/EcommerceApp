using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

// The search result is cached in the Redis container, so these tests run against the same cache as production.
public sealed class SearchProductTests
{
    private const string SearchUrl = "/api/v1/products?page=1&pageSize=10";

    private readonly IntegrationTestFactory _factory;

    public SearchProductTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SearchProduct_ShouldServeTheCachedResult_UntilAProductIsChangedThroughTheApi()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category, ProductData.CreateProduct(category.Id, name: "Keyboard"));

        using HttpClient anonymousClient = _factory.CreateClient();

        await SearchAsync(anonymousClient);

        // This row skips the handlers, so nothing removes the cached search.
        await SeedAsync(ProductData.CreateProduct(category.Id, name: "Mouse"));

        // Act
        PagedResponse<ProductResponse> cached = await SearchAsync(anonymousClient);

        using HttpClient adminClient = _factory.CreateAdminClient();

        await adminClient.PostAsJsonAsync("/api/v1/products", ProductData.Create(category.Id.Value), cancellationToken: TestContext.Current.CancellationToken);

        PagedResponse<ProductResponse> afterAdd = await SearchAsync(anonymousClient);

        // Assert
        Assert.Equal(["Keyboard"], cached.Items.Select(p => p.Name));
        Assert.Equal(3, afterAdd.Items.Count);
    }

    [Fact]
    public async Task SearchProduct_ShouldNotCacheAKeywordSearch_WhileANoKeywordSearchIsStillCached()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category, ProductData.CreateProduct(category.Id, name: "Keyboard"));

        using HttpClient client = _factory.CreateClient();

        const string keywordUrl = "/api/v1/products?page=1&pageSize=10&keyword=board";

        await SearchAsync(client);
        await SearchAsync(client, keywordUrl);

        // This row skips the handlers, so nothing removes a cached search.
        await SeedAsync(ProductData.CreateProduct(category.Id, name: "Whiteboard"));

        // Act
        PagedResponse<ProductResponse> withKeyword = await SearchAsync(client, keywordUrl);
        PagedResponse<ProductResponse> withoutKeyword = await SearchAsync(client);

        // Assert
        Assert.Equal(["Keyboard", "Whiteboard"], withKeyword.Items.Select(p => p.Name).Order());
        Assert.Equal(["Keyboard"], withoutKeyword.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task SearchProduct_ShouldShareTheCachedResult_WhenPageIsZeroOrOne()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category, ProductData.CreateProduct(category.Id, name: "Keyboard"));

        using HttpClient client = _factory.CreateClient();

        await SearchAsync(client, "/api/v1/products?page=1&pageSize=10");

        await SeedAsync(ProductData.CreateProduct(category.Id, name: "Mouse"));

        // Act
        PagedResponse<ProductResponse> pageZero = await SearchAsync(client, "/api/v1/products?page=0&pageSize=10");

        // Assert
        Assert.Equal(["Keyboard"], pageZero.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task SearchProduct_ShouldTreatABlankKeywordAsNoKeyword_AndUseTheDefaultPaging()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category, ProductData.CreateProduct(category.Id, name: "Keyboard"));

        using HttpClient client = _factory.CreateClient();

        // Act: a blank keyword must not filter by spaces, and page and pageSize may be left out.
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"/api/v1/products?keyword={Uri.EscapeDataString("   ")}");

        // Assert
        Assert.Equal(["Keyboard"], result.Items.Select(p => p.Name));
        Assert.Equal(1, result.Page);
        Assert.Equal(10, result.PageSize);
    }

    [Fact]
    public async Task SearchProduct_ShouldReturnEveryRowOnce_WhenPagingThroughRowsWithTheSameSortValue()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        List<Product> products = [.. Enumerable.Range(0, 5).Select(_ => ProductData.CreateProduct(category.Id, name: "Same name"))];

        await SeedAsync(category);
        await SeedAsync([.. products]);

        using HttpClient client = _factory.CreateClient();

        // Act
        List<Guid> seen = [];

        for (int page = 1; page <= 3; page++)
        {
            PagedResponse<ProductResponse> result = await SearchAsync(client, $"/api/v1/products?page={page}&pageSize=2&sortColumn=Name");

            seen.AddRange(result.Items.Select(p => p.Id));
        }

        // Assert
        Assert.Equal(5, seen.Count);
        Assert.Equal(products.Select(p => p.Id.Value).Order(), seen.Order());
    }

    [Theory]
    [InlineData("", 1, 2, 5, 2)]
    [InlineData("", 3, 2, 5, 1)]
    [InlineData("", 4, 2, 5, 0)]
    [InlineData("keyboard", 1, 2, 3, 2)]
    [InlineData("keyboard", 2, 2, 3, 1)]
    [InlineData("keyboard", 5, 2, 3, 0)]
    [InlineData("nothing matches this", 1, 2, 0, 0)]
    public async Task SearchProduct_ShouldReturnTheTotalOfAllMatches_OnEveryPage(string keyword, int page, int pageSize, int expectedTotal, int expectedItems)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProduct(category.Id, name: "Mechanical keyboard"),
            ProductData.CreateProduct(category.Id, name: "Wireless keyboard"),
            ProductData.CreateProduct(category.Id, name: "Keyboard tray"),
            ProductData.CreateProduct(category.Id, name: "Mouse"),
            ProductData.CreateProduct(category.Id, name: "Monitor"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"/api/v1/products?page={page}&pageSize={pageSize}&keyword={Uri.EscapeDataString(keyword)}");

        // Assert
        Assert.Equal(expectedTotal, result.TotalCount);
        Assert.Equal(expectedItems, result.Items.Count);
        Assert.Equal(page > 1, result.HasPreviousPage);
        Assert.Equal(page * pageSize < expectedTotal, result.HasNextPage);
    }

    [Theory]
    [InlineData("100%", "100% cotton shirt")]
    [InlineData("e_c", "snake_case lamp")]
    [InlineData("k\\s", "back\\slash")]
    public async Task SearchProduct_ShouldMatchTheKeywordLiterally_WhenItContainsALikeWildcard(string keyword, string expectedName)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProduct(category.Id, name: "100% cotton shirt"),
            ProductData.CreateProduct(category.Id, name: "100 cotton shirt"),
            ProductData.CreateProduct(category.Id, name: "snake_case lamp"),
            ProductData.CreateProduct(category.Id, name: "snakeXcase lamp"),
            ProductData.CreateProduct(category.Id, name: "back\\slash"),
            ProductData.CreateProduct(category.Id, name: "backslash"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"/api/v1/products?page=1&pageSize=10&keyword={Uri.EscapeDataString(keyword)}");

        // Assert
        Assert.Equal([expectedName], result.Items.Select(p => p.Name));
    }

    [Theory]
    [InlineData("pageSize=10&sortColumn=Quantity")]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=10&keyword=ab")]
    [InlineData("pageSize=10&market=Europe")]
    [InlineData("pageSize=10&minPrice=10")]
    [InlineData("pageSize=10&spec=Colour")]
    [InlineData("pageSize=10&spec=")]
    public async Task SearchProduct_ShouldReturnBadRequest_WhenTheSearchIsInvalid(string queryString)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"/api/v1/products?page=1&{queryString}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("&market=Bangladesh", new[] { "Cable", "Mouse" })]
    [InlineData("&market=International", new[] { "Keyboard", "Mouse" })]
    [InlineData("", new[] { "Cable", "Keyboard", "Mouse" })]
    public async Task SearchProduct_ShouldReturnOnlyWhatIsSoldInTheMarket_WhenAMarketIsChosen(string marketQuery, string[] expectedNames)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProductWithPrices(category.Id, 500m, null, "Cable"),
            ProductData.CreateProductWithPrices(category.Id, null, 20m, "Keyboard"),
            ProductData.CreateProductWithPrices(category.Id, 1500m, 15m, "Mouse"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"{SearchUrl}&sortColumn=Name{marketQuery}");

        // Assert
        Assert.Equal(expectedNames, result.Items.Select(p => p.Name));
        Assert.Equal(expectedNames.Length, result.TotalCount);

        // Both prices are returned, whatever the market.
        ProductResponse mouse = Assert.Single(result.Items, p => p.Name == "Mouse");
        Assert.Equal(1500m, mouse.PriceBdt);
        Assert.Equal(15m, mouse.PriceUsd);
    }

    // The BDT and USD prices put these products in different orders, and each range leaves a different one out.
    [Theory]
    [InlineData("Bangladesh", 100, 300, "asc", new[] { "A", "E", "B", "C" })]
    [InlineData("Bangladesh", 100, 300, "desc", new[] { "C", "B", "E", "A" })]
    [InlineData("International", 10, 30, "asc", new[] { "B", "C", "D", "A" })]
    [InlineData("International", 10, 30, "desc", new[] { "A", "D", "C", "B" })]
    public async Task SearchProduct_ShouldFilterAndSortByTheMarketPrice_WhenSearchingByPrice(string market, int minPrice, int maxPrice, string sortOrder, string[] expectedNames)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProductWithPrices(category.Id, 100m, 30m, "A"),
            ProductData.CreateProductWithPrices(category.Id, 200m, 10m, "B"),
            ProductData.CreateProductWithPrices(category.Id, 300m, 20m, "C"),
            ProductData.CreateProductWithPrices(category.Id, 1000m, 25m, "D"),
            ProductData.CreateProductWithPrices(category.Id, 150m, 500m, "E"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"{SearchUrl}&market={market}&minPrice={minPrice}&maxPrice={maxPrice}&sortColumn=PriceAmount&sortOrder={sortOrder}");

        // Assert
        Assert.Equal(expectedNames, result.Items.Select(p => p.Name));
        Assert.Equal(expectedNames.Length, result.TotalCount);
    }

    [Fact]
    public async Task SearchProduct_ShouldNotServeAnotherMarketsCachedResult_WhenOnlyTheMarketDiffers()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProductWithPrices(category.Id, 500m, null, "Cable"),
            ProductData.CreateProductWithPrices(category.Id, null, 20m, "Keyboard"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> bangladesh = await SearchAsync(client, $"{SearchUrl}&market=Bangladesh");
        PagedResponse<ProductResponse> international = await SearchAsync(client, $"{SearchUrl}&market=International");
        PagedResponse<ProductResponse> noMarket = await SearchAsync(client);

        // Assert
        Assert.Equal(["Cable"], bangladesh.Items.Select(p => p.Name));
        Assert.Equal(["Keyboard"], international.Items.Select(p => p.Name));
        Assert.Equal(2, noMarket.TotalCount);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("old")]
    [InlineData("oldAmount")]
    public async Task SearchProduct_ShouldReturnTheProduct_WhenSomePriceColumnsAreNull(string nullColumns)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, 100m);

        await SeedAsync(category, keyboard);
        await _factory.ExecuteScopeAsync(sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            return nullColumns switch
            {
                "new" => ProductData.ClearNewPricesAsync(db, keyboard.Id),
                "old" => ProductData.ClearOldPricesAsync(db, keyboard.Id),
                _ => ProductData.ClearOldAmountAsync(db, keyboard.Id)
            };
        });

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client);

        // Assert
        ProductResponse product = Assert.Single(result.Items);
        Assert.Null(product.PriceBdt);
        Assert.Equal(nullColumns == "new" ? null : 100m, product.PriceUsd);
    }

    [Fact]
    public async Task SearchProduct_ShouldNotSendSpecifications_WhenTheProductHasThem()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        Product keyboard = ProductData.CreateProduct(category.Id, specifications: [ProductSpecification.Create("Colour", "Red").Value]);

        await SeedAsync(category, keyboard);

        using HttpClient client = _factory.CreateClient();

        // Act
        JsonElement page = await client.GetFromJsonAsync<JsonElement>(SearchUrl, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        JsonElement item = Assert.Single(page.GetProperty("items").EnumerateArray().ToList());
        Assert.False(item.TryGetProperty("specifications", out _));
    }

    [Fact]
    public async Task SearchProduct_ShouldReturnProductsFromTheDatabase_WhenRedisIsDown()
    {
        // Arrange
        // Starting the extra host seeds development data when it finds no users. Start it on an empty
        // database (leftovers from other tests can collide with the seed), then reset to remove the seed.
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factoryWithoutRedis = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.UseRedisThatIsDown()));

        using HttpClient client = factoryWithoutRedis.CreateClient();

        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category, ProductData.CreateProduct(category.Id, name: "Keyboard"));

        // Act: two searches. The first one also waits for the client's first connection attempt (up to its
        // 5 s connect timeout), once per process; only then does the client know Redis is down.
        var stopwatch = Stopwatch.StartNew();
        PagedResponse<ProductResponse> first = await SearchAsync(client);
        TimeSpan firstTime = stopwatch.Elapsed;

        stopwatch.Restart();
        PagedResponse<ProductResponse> second = await SearchAsync(client);
        TimeSpan secondTime = stopwatch.Elapsed;

        TestContext.Current.TestOutputHelper?.WriteLine($"Search with Redis down: {firstTime.TotalMilliseconds:F0} ms, then {secondTime.TotalMilliseconds:F0} ms");

        // Assert: the reason GET /health reports a Redis failure as Degraded, not Unhealthy.
        Assert.Equal(["Keyboard"], first.Items.Select(p => p.Name));
        Assert.Equal(["Keyboard"], second.Items.Select(p => p.Name));

        // From then on, the Redis client fails fast instead of holding each command until its 5 s timeout.
        Assert.True(secondTime < TimeSpan.FromSeconds(1), $"Second search took {secondTime}");
    }

    [Theory]
    [InlineData("spec=Colour:Red", new[] { "A" })]
    [InlineData("spec=Colour:Red&spec=Colour:Blue", new[] { "A", "B", "C" })]
    [InlineData("spec=Colour:Red&spec=Colour:Blue&spec=Capacity:1.7%20L", new[] { "A", "B" })]
    [InlineData("spec=Colour:Red&spec=Capacity:1%20L", new string[0])]
    [InlineData("spec=Colour:Red&spec=Colour:Red", new[] { "A" })]
    [InlineData("spec=%20Colour%20:%20Red%20", new[] { "A" })]
    [InlineData("spec=colour:Red", new string[0])]
    [InlineData("spec=Colour:red", new string[0])]
    public async Task SearchProduct_ShouldMatchAnyValueOfANameAndEveryName_WhenSpecificationsAreGiven(string specs, string[] expectedNames)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProduct(category.Id, name: "A", specifications: ProductData.Specifications(("Colour", "Red"), ("Capacity", "1.7 L"))),
            ProductData.CreateProduct(category.Id, name: "B", specifications: ProductData.Specifications(("Colour", "Blue"), ("Capacity", "1.7 L"))),
            ProductData.CreateProduct(category.Id, name: "C", specifications: ProductData.Specifications(("Colour", "Blue"), ("Capacity", "1 L"))),
            ProductData.CreateProduct(category.Id, name: "D"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"{SearchUrl}&sortColumn=Name&{specs}");

        // Assert
        Assert.Equal(expectedNames, result.Items.Select(p => p.Name));
        Assert.Equal(expectedNames.Length, result.TotalCount);
    }

    [Fact]
    public async Task SearchProduct_ShouldCountEveryMatch_WhenSpecificationsAreCombinedWithTheOtherFilters()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        IReadOnlyList<ProductSpecification> red = ProductData.Specifications(("Colour", "Red"));

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProduct(category.Id, currencyCode: "BDT", name: "Red mug", specifications: red),
            ProductData.CreateProduct(category.Id, currencyCode: "BDT", name: "Red cup", specifications: red),
            ProductData.CreateProduct(category.Id, currencyCode: "USD", name: "Red jug", specifications: red),
            ProductData.CreateProduct(category.Id, currencyCode: "BDT", name: "Blue mug"));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"/api/v1/products?page=2&pageSize=1&sortColumn=Name&categoryId={category.Id.Value}&market=Bangladesh&keyword=red&spec=Colour:Red");

        // Assert
        Assert.Equal(["Red mug"], result.Items.Select(p => p.Name));
        Assert.Equal(2, result.TotalCount);
    }

    [Theory]
    [InlineData("12\" wide", "12 wide")]
    [InlineData("back\\slash", "backslash")]
    [InlineData("100%", "100")]
    [InlineData("a_c", "abc")]
    [InlineData("ratio 4:3", "ratio 4")]
    [InlineData("🫖 sage", "sage")]
    public async Task SearchProduct_ShouldMatchTheSpecificationAsPlainText_WhenItHasSpecialCharacters(string value, string otherValue)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();

        await SeedAsync(category);
        await SeedAsync(
            ProductData.CreateProduct(category.Id, name: "Match", specifications: ProductData.Specifications(("Note", value))),
            ProductData.CreateProduct(category.Id, name: "Other", specifications: ProductData.Specifications(("Note", otherValue))));

        using HttpClient client = _factory.CreateClient();

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, $"{SearchUrl}&spec={Uri.EscapeDataString($"Note:{value}")}");

        // Assert
        Assert.Equal(["Match"], result.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task SearchProduct_ShouldNotCacheASpecificationSearch()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Category category = CategoryData.Create();
        IReadOnlyList<ProductSpecification> red = ProductData.Specifications(("Colour", "Red"));

        await SeedAsync(category, ProductData.CreateProduct(category.Id, name: "Mug", specifications: red));

        using HttpClient client = _factory.CreateClient();

        const string url = "/api/v1/products?page=1&pageSize=10&spec=Colour:Red";

        await SearchAsync(client, url);

        // This row skips the handlers, so nothing would remove a cached search.
        await SeedAsync(ProductData.CreateProduct(category.Id, name: "Cup", specifications: red));

        // Act
        PagedResponse<ProductResponse> result = await SearchAsync(client, url);

        // Assert
        Assert.Equal(2, result.TotalCount);
    }

    private static Task<PagedResponse<ProductResponse>> SearchAsync(HttpClient client)
    {
        return SearchAsync(client, SearchUrl);
    }

    private static async Task<PagedResponse<ProductResponse>> SearchAsync(HttpClient client, string url)
    {
        PagedResponse<ProductResponse>? page = await client.GetFromJsonAsync<PagedResponse<ProductResponse>>(url, cancellationToken: TestContext.Current.CancellationToken);

        return page!;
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

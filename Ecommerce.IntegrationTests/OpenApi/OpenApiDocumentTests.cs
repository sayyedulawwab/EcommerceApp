using System.Net.Http.Json;
using System.Text.Json;
using Ecommerce.Domain.Orders;
using Ecommerce.IntegrationTests.Infrastructure;

namespace Ecommerce.IntegrationTests.OpenApi;

// Clients generate their types from this document, so a gap in it becomes a wrong type there.
public sealed class OpenApiDocumentTests
{
    private readonly IntegrationTestFactory _factory;

    public OpenApiDocumentTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetDocument_ShouldDescribeTheSuccessResponseOfEveryOperation()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        JsonElement document = await _factory.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        Assert.All(
            document.GetProperty("paths").EnumerateObject().SelectMany(path => path.Value.EnumerateObject()
                .Select(operation => (Path: path.Name, Operation: operation))),
            item =>
            {
                JsonProperty[] successes = [.. item.Operation.Value.GetProperty("responses").EnumerateObject()
                    .Where(response => response.Name.StartsWith('2'))];

                // Placing an order answers 201, or 200 when the same order was sent before.
                if (item.Path == "/api/v1/orders" && item.Operation.Name == "post")
                {
                    Assert.Equal(["200", "201"], successes.Select(response => response.Name).Order());
                }
                // The gateway's return answers only with a redirect.
                else if (item.Path == "/api/v1/payments/sslcommerz/return")
                {
                    Assert.Empty(successes);
                    Assert.True(item.Operation.Value.GetProperty("responses").TryGetProperty("303", out _));
                }
                else
                {
                    Assert.Single(successes);
                }

                Assert.All(successes, success =>
                {
                    // Only 204 and the answer to the gateway's notice have no body. The one body that isn't JSON
                    // is a picture.
                    if (success.Name != "204" && item.Path != "/api/v1/payments/sslcommerz/ipn")
                    {
                        JsonElement content = success.Value.GetProperty("content");
                        string type = content.TryGetProperty("image/png", out _) ? "image/png" : "application/json";

                        Assert.True(content.GetProperty(type).TryGetProperty("schema", out _));
                    }
                });
            });
    }

    [Fact]
    public async Task GetDocument_ShouldDescribeNumbersOnlyAsNumbers()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        JsonElement document = await _factory.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain(TypeLists(document), types =>
            types.Contains("string") && (types.Contains("number") || types.Contains("integer")));
    }

    [Fact]
    public async Task GetDocument_ShouldMarkOnlyTheAlwaysSentPropertiesAsRequired()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        JsonElement document = await _factory.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        JsonElement schemas = document.GetProperty("components").GetProperty("schemas");

        // UpdatedOnUtc and the two prices are the properties that can be null.
        Assert.Equal(
            ["categoryId", "createdOnUtc", "description", "id", "images", "name", "quantity", "reviews"],
            RequiredProperties(schemas.GetProperty("ProductResponse")));

        Assert.Equal(["id", "url"], RequiredProperties(schemas.GetProperty("ProductImageResponse")));

        // One product by ID also always sends its specifications, which the list doesn't have.
        Assert.Equal(
            ["categoryId", "createdOnUtc", "description", "id", "images", "name", "quantity", "reviews", "specifications"],
            RequiredProperties(schemas.GetProperty("ProductDetailResponse")));

        // A request must still send both prices, even as null.
        Assert.Superset(
            new HashSet<string?> { "priceBdt", "priceUsd" },
            RequiredProperties(schemas.GetProperty("AddProductRequest")).ToHashSet());
        Assert.Superset(
            new HashSet<string?> { "priceBdt", "priceUsd", "expectedQuantity" },
            RequiredProperties(schemas.GetProperty("EditProductRequest")).ToHashSet());

        JsonElement page = schemas.GetProperty("PagedListOfProductResponse");

        Assert.Equal(["hasNextPage", "hasPreviousPage", "items", "page", "pageSize", "totalCount"], RequiredProperties(page));
        Assert.Equal("array", page.GetProperty("properties").GetProperty("items").GetProperty("type").GetString());

        Assert.Equal(["code"], RequiredProperties(schemas.GetProperty("ApiProblemDetails")));
    }

    [Fact]
    public async Task GetDocument_ShouldListTheCountryCodesAnOrderAddressTakes()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Act
        JsonElement document = await _factory.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        JsonElement country = document.GetProperty("components").GetProperty("schemas")
            .GetProperty("PlaceOrderAddressRequest").GetProperty("properties").GetProperty("country");

        Assert.Equal(
            Countries.All.Order(StringComparer.Ordinal),
            country.GetProperty("enum").EnumerateArray().Select(code => code.GetString()));
    }

    private static IEnumerable<string?> RequiredProperties(JsonElement schema)
    {
        return schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()).Order(StringComparer.Ordinal);
    }

    // Every "type" in the document that is a list, such as ["null", "string"].
    private static IEnumerable<string?[]> TypeLists(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().SelectMany(TypeLists);
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        return element.EnumerateObject().SelectMany(property =>
            property.Name == "type" && property.Value.ValueKind == JsonValueKind.Array
                ? [property.Value.EnumerateArray().Select(type => type.GetString()).ToArray()]
                : TypeLists(property.Value));
    }
}

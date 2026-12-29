using System.Net;
using System.Net.Http.Json;
using System.Text;
using Ecommerce.API.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;

namespace Ecommerce.IntegrationTests.Errors;

// Requests that can't be bound never reach a handler. Their 400 has the shape of a validation error.
public sealed class InvalidRequestTests
{
    private readonly IntegrationTestFactory _factory;

    public InvalidRequestTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    // A number sent as text.
    [InlineData("/api/v1/orders", """{"orderItems":[{"productId":"3fa85f64-5717-4562-b3fc-2c963f66afa6","quantity":"5"}]}""", "OrderItems[0].Quantity")]
    [InlineData("/api/v1/reviews", """{"productId":"3fa85f64-5717-4562-b3fc-2c963f66afa6","rating":"5","comment":"Good"}""", "Rating")]
    // Broken JSON: the parser still says where it stopped.
    [InlineData("/api/v1/categories", """{"name": "Electronics", "code": """, "Code")]
    [InlineData("/api/v1/categories", "not json", "Request.InvalidBody")]
    // Missing required fields, and no body at all.
    [InlineData("/api/v1/products", """{"name":"Laptop"}""", "Request.InvalidBody")]
    [InlineData("/api/v1/categories", "", "Request.InvalidBody")]
    [InlineData("/api/v1/categories", "null", "Request.InvalidBody")]
    public async Task SendRequest_ShouldReturnBadRequestWithoutParserDetails_WhenTheBodyCannotBeRead(
        string path,
        string body,
        string expectedErrorCode)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateAdminClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await client.PostAsync(path, content, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Validation.General", problem.Code);
        Assert.NotNull(problem.Errors);
        Assert.Equal([expectedErrorCode], problem.Errors.Select(error => error.Code));

        string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("System.", json, StringComparison.Ordinal);
        Assert.DoesNotContain("JSON deserialization", json, StringComparison.Ordinal);
        Assert.DoesNotContain("LineNumber", json, StringComparison.Ordinal);
        Assert.DoesNotContain("BytePosition", json, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderRequest", json, StringComparison.Ordinal);
        Assert.DoesNotContain("ReviewRequest", json, StringComparison.Ordinal);
        Assert.DoesNotContain("CategoryRequest", json, StringComparison.Ordinal);
        Assert.DoesNotContain("ProductRequest", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddCategory_ShouldReturnBadRequestNamingEachField_WhenTheBodyIsAnEmptyObject()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateAdminClient();
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/v1/categories", content, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.NotNull(problem.Errors);
        Assert.Equal(["Code", "Name"], problem.Errors.Select(error => error.Code).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("/api/v1/products?page=abc", "Page")]
    [InlineData("/api/v1/products?minPrice=cheap", "MinPrice")]
    [InlineData("/api/v1/products/not-a-guid", "Id")]
    public async Task SendRequest_ShouldReturnBadRequestNamingTheField_WhenAQueryOrRouteValueIsInvalid(
        string path,
        string expectedErrorCode)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        ApiProblemDetails? problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("Validation.General", problem.Code);
        Assert.NotNull(problem.Errors);
        ApiFieldError error = Assert.Single(problem.Errors);
        Assert.Equal(expectedErrorCode, error.Code);
        Assert.Equal("The value is missing or not valid", error.Detail);
    }
}

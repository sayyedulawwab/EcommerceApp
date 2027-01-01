using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Domain.Products;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

// The body limit is enforced by the web server, which the in-memory test server doesn't do, so these run on Kestrel.
public sealed class UploadSizeLimitTests
{
    private readonly IntegrationTestFactory _factory;

    public UploadSizeLimitTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(6)]
    [InlineData(40)]
    public async Task AddProductImage_ShouldReturnContentTooLarge_WhenTheBodyIsOverTheLimit(int megabytes)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = await StartKestrelAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = CreateClient(factory, Roles.Admin);

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png(megabytes * 1024 * 1024));

        // Assert
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("Request.TooLarge", await CodeAsync(response));
        Assert.Empty(await ProductImageSetup.ImagesAsync(_factory, product));
        Assert.Empty(await ProductImageSetup.FilesAsync(_factory, product));
    }

    [Fact]
    public async Task AddShopImage_ShouldReturnContentTooLarge_WhenTheBodyIsOverTheLimit()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = await StartKestrelAsync();

        using HttpClient adminClient = CreateClient(factory, Roles.Admin);

        // Act
        HttpResponseMessage response = await ShopImageSetup.PostAsync(adminClient, ImageData.Png(6 * 1024 * 1024));

        // Assert
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("Request.TooLarge", await CodeAsync(response));
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task AddProductImage_ShouldRefuseTheCallerBeforeTheBody_WhenItIsNotAnAdmin(string? role, HttpStatusCode expected)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = await StartKestrelAsync();

        using HttpClient client = CreateClient(factory, role);

        // Act
        HttpResponseMessage response = await ImageData.UploadAsync(client, Guid.CreateVersion7(), ImageData.Png(40 * 1024 * 1024));

        // Assert: not 413, so the body was never looked at.
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task AddCategory_ShouldReturnContentTooLarge_WhenTheBodyIsOverTheServersLimit()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = await StartKestrelAsync();

        using HttpClient adminClient = CreateClient(factory, Roles.Admin);

        // StringContent sends its length, so the server refuses the body before any of it is sent. PostAsJsonAsync
        // doesn't, and the server closing the connection halfway can reach the client as an error, not a response.
        using var body = new StringContent($$"""{"name":"{{new string('a', 30 * 1024 * 1024)}}","code":"BIG"}""", Encoding.UTF8, "application/json");

        // Act: Kestrel's own limit is about 28.6 MB.
        HttpResponseMessage response = await adminClient.PostAsync("/api/v1/categories", body, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("Request.TooLarge", await CodeAsync(response));
    }

    [Fact]
    public async Task GetOrderQuote_ShouldReturnContentTooLarge_WhenAnAnonymousBodyIsOverTheLimit()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        await using WebApplicationFactory<Program> factory = await StartKestrelAsync();

        using HttpClient client = CreateClient(factory, role: null);

        using var body = new StringContent($$"""{"market":"Bangladesh","items":[{{string.Join(',', Enumerable.Repeat("null", 20_000))}}]}""", Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/v1/orders/quote", body, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("Request.TooLarge", await CodeAsync(response));
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);

        return problem.Extensions["code"]?.ToString();
    }

    // A null role means not signed in; an empty one means a signed-in customer.
    private static HttpClient CreateClient(WebApplicationFactory<Program> factory, string? role)
    {
        string address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.First() ?? throw new InvalidOperationException("The server has no address.");

        var client = new HttpClient { BaseAddress = new Uri(address) };

        client.DefaultRequestHeaders.Add(IntegrationTestFactory.CsrfHeaderName, "1");

        // The body is sent only after the server asks for it, so the client reads a refusal instead of failing to send.
        client.DefaultRequestHeaders.ExpectContinue = true;

        if (role is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(TestAuthenticationHandler.AuthenticationScheme);

            if (role.Length > 0)
            {
                client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, role);
            }
        }

        return client;
    }

    private async Task<WebApplicationFactory<Program>> StartKestrelAsync()
    {
        // A free port. Without this the derived factory listens on the default port, which may be in use.
        WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder => builder.UseUrls("http://127.0.0.1:0"));

        factory.UseKestrel(0);
        factory.StartServer();

        // Starting a host seeds development data into an empty database: reset to remove it.
        await _factory.ResetDatabaseAsync();

        return factory;
    }
}

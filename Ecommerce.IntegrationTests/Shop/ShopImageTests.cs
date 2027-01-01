using System.Net;
using System.Net.Http.Json;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Shop;

public sealed class ShopImageTests
{
    private readonly IntegrationTestFactory _factory;

    public ShopImageTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AddShopImage_ShouldServeTheFileToAnyone_WhenItIsAPicture()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        byte[] file = ImageData.Webp(200_000);

        using HttpClient adminClient = _factory.CreateAdminClient();
        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        ShopImageSetup.Uploaded uploaded = await ShopImageSetup.UploadAsync(adminClient, file);
        HttpResponseMessage response = await anonymousClient.GetAsync(uploaded.Url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal($"/api/v1/shop/content/images/{uploaded.Id}", uploaded.Url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("public, max-age=31536000, immutable", Assert.Single(response.Headers.GetValues("Cache-Control")));
        Assert.Equal(file, await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.True(await ShopImageSetup.HasRowAsync(_factory, uploaded));
    }

    [Theory]
    [InlineData("<svg></svg>")]
    [InlineData("")]
    public async Task AddShopImage_ShouldReturnBadRequest_WhenTheFileIsNotAPicture(string text)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await ShopImageSetup.PostAsync(adminClient, System.Text.Encoding.UTF8.GetBytes(text));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
    }

    [Fact]
    public async Task AddShopImage_ShouldReturnContentTooLarge_WhenTheFileIsOneByteOverTheLimit()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await ShopImageSetup.PostAsync(adminClient, ImageData.Png((5 * 1024 * 1024) + 1));

        // Assert
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("ShopImage.TooLarge", await CodeAsync(response));
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
    }

    [Fact]
    public async Task AddShopImage_ShouldRefuseTheCaller_WhenItIsNotAnAdmin()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        HttpResponseMessage customer = await ShopImageSetup.PostAsync(_factory.Client, ImageData.Png());
        HttpResponseMessage anonymous = await ShopImageSetup.PostAsync(anonymousClient, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, customer.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
    }

    [Fact]
    public async Task AddShopImage_ShouldReturnServiceUnavailableAndKeepNothing_WhenStorageFails()
    {
        // Arrange
        var storage = new HookedFileStorage(_factory.Services.GetRequiredService<IFileStorage>())
        {
            SaveResult = Result.Failure(FileStorageErrors.Unavailable)
        };
        await using WebApplicationFactory<Program> failing = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IFileStorage>(storage)));

        using HttpClient adminClient = await CreateAdminClientAsync(failing);

        // Act
        HttpResponseMessage response = await ShopImageSetup.PostAsync(adminClient, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
    }

    [Fact]
    public async Task AddShopImage_ShouldFailAndKeepNothing_WhenSavingTheRowFails()
    {
        // Arrange
        var saves = new FailingSaves();
        await using WebApplicationFactory<Program> failing = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(saves))));

        using HttpClient adminClient = await CreateAdminClientAsync(failing);
        int filesBefore = await ShopImageSetup.CountFilesAsync(_factory);

        saves.Fails = true;

        // Act
        HttpResponseMessage response = await ShopImageSetup.PostAsync(adminClient, ImageData.Png());

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, await ShopImageSetup.CountAsync(_factory));
        Assert.Equal(filesBefore, await ShopImageSetup.CountFilesAsync(_factory));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetShopImage_ShouldReturnNotFound_WhenThereIsNoPictureOrNoFile(bool rowExists)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();
        string url = $"/api/v1/shop/content/images/{Guid.CreateVersion7()}";

        if (rowExists)
        {
            using HttpClient adminClient = _factory.CreateAdminClient();
            ShopImageSetup.Uploaded uploaded = await ShopImageSetup.UploadAsync(adminClient);
            url = uploaded.Url;
            await _factory.Services.GetRequiredService<IFileStorage>()
                .DeleteAsync($"shop/{uploaded.Id}", TestContext.Current.CancellationToken);
        }

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await anonymousClient.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("ShopImage.NotFound", await CodeAsync(response));
        Assert.False(response.Headers.Contains("Cache-Control"));
    }

    [Fact]
    public async Task GetShopImage_ShouldReturnServiceUnavailable_WhenStorageIsOff()
    {
        // Arrange
        await using WebApplicationFactory<Program> off = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Storage:Provider"] = "" })));

        off.CreateClient().Dispose();
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();
        ShopImageSetup.Uploaded uploaded = await ShopImageSetup.UploadAsync(adminClient);

        using HttpClient client = off.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync(uploaded.Url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);

        return problem.Extensions["code"]?.ToString();
    }

    // Starting a host seeds development data into an empty database: start it, then reset.
    private async Task<HttpClient> CreateAdminClientAsync(WebApplicationFactory<Program> host)
    {
        HttpClient client = host.CreateClient();
        await _factory.ResetDatabaseAsync();

        client.DefaultRequestHeaders.Add("Authorization", TestAuthenticationHandler.AuthenticationScheme);
        client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Ecommerce.Application.Abstractions.Auth.Roles.Admin);

        return client;
    }
}

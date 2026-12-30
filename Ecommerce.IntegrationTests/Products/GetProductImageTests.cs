using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Azure.Storage.Blobs;
using Ecommerce.Application.Products;
using Ecommerce.Domain.Products;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Products;

public sealed class GetProductImageTests
{
    private readonly IntegrationTestFactory _factory;

    public GetProductImageTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetProductImage_ShouldReturnTheFile_WhenAnyoneAsks()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);
        byte[] file = ImageData.Webp(200_000);

        using HttpClient adminClient = _factory.CreateAdminClient();
        ProductImageSetup.Uploaded uploaded = await ProductImageSetup.UploadAsync(adminClient, product, file);

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await anonymousClient.GetAsync(uploaded.Url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("public, max-age=31536000, immutable", Assert.Single(response.Headers.GetValues("Cache-Control")));
        Assert.Equal(file, await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetProductImage_ShouldReturnNotFound_WhenThereIsNoPictureOrNoFile(bool rowExists)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);
        string url = $"/api/v1/product-images/{Guid.CreateVersion7()}";

        if (rowExists)
        {
            using HttpClient adminClient = _factory.CreateAdminClient();
            url = (await ProductImageSetup.UploadAsync(adminClient, product)).Url;

            ProductImage image = Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));

            await _factory.Services.GetRequiredService<BlobContainerClient>()
                .DeleteBlobAsync(image.StorageKey, cancellationToken: TestContext.Current.CancellationToken);
        }

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        HttpResponseMessage response = await anonymousClient.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNotCacheable(response);
    }

    [Fact]
    public async Task GetProductImage_ShouldReturnUnavailableAndKeepTheShopWorking_WhenStorageIsDown()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        // Nothing listens on port 1: the storage is stopped.
        string accountKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        await using WebApplicationFactory<Program> factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Azure:ConnectionString"] =
                    $"DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey={accountKey};BlobEndpoint=http://127.0.0.1:1/devstoreaccount1;"
            })));

        factory.CreateClient().Dispose();

        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient workingAdminClient = _factory.CreateAdminClient();
        ProductImageSetup.Uploaded uploaded = await ProductImageSetup.UploadAsync(workingAdminClient, product);

        using HttpClient adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = workingAdminClient.DefaultRequestHeaders.Authorization;
        adminClient.DefaultRequestHeaders.Add(TestAuthenticationHandler.RoleHeaderName, Ecommerce.Application.Abstractions.Auth.Roles.Admin);

        // Act
        HttpResponseMessage read = await adminClient.GetAsync(uploaded.Url, TestContext.Current.CancellationToken);
        HttpResponseMessage upload = await ImageData.UploadAsync(adminClient, product.Id.Value, ImageData.Png());
        HttpResponseMessage list = await adminClient.GetAsync("/api/v1/products", TestContext.Current.CancellationToken);
        HttpResponseMessage page = await adminClient.GetAsync($"/api/v1/products/{product.Id.Value}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, read.StatusCode);
        AssertNotCacheable(read);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, upload.StatusCode);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));
    }

    [Fact]
    public async Task GetProducts_ShouldListEachProductsPicturesInUploadOrder_WhenTheyHaveSome()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product keyboard = await ProductImageSetup.SeedProductAsync(_factory, "Keyboard");
        Product mouse = await ProductImageSetup.SeedProductAsync(_factory, "Mouse");
        Product cable = await ProductImageSetup.SeedProductAsync(_factory, "Cable");

        using HttpClient adminClient = _factory.CreateAdminClient();

        Guid first = (await ProductImageSetup.UploadAsync(adminClient, keyboard)).Id;
        Guid mouseImage = (await ProductImageSetup.UploadAsync(adminClient, mouse)).Id;
        Guid second = (await ProductImageSetup.UploadAsync(adminClient, keyboard)).Id;

        using HttpClient anonymousClient = _factory.CreateClient();

        // Act
        Page? list = await anonymousClient.GetFromJsonAsync<Page>("/api/v1/products", TestContext.Current.CancellationToken);
        Item? page = await anonymousClient.GetFromJsonAsync<Item>($"/api/v1/products/{keyboard.Id.Value}", TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(list);
        Assert.NotNull(page);
        Assert.Equal([first, second], list.Items.Single(item => item.Id == keyboard.Id.Value).Images.Select(image => image.Id));
        Assert.Equal([mouseImage], list.Items.Single(item => item.Id == mouse.Id.Value).Images.Select(image => image.Id));
        Assert.Empty(list.Items.Single(item => item.Id == cable.Id.Value).Images);
        Assert.Equal([first, second], page.Images.Select(image => image.Id));
        Assert.Equal($"/api/v1/product-images/{first}", page.Images[0].Url);
    }

    private static void AssertNotCacheable(HttpResponseMessage response)
    {
        Assert.False(response.Headers.Contains("X-Content-Type-Options"));
        Assert.DoesNotContain("immutable", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    private sealed record Page(List<Item> Items);

    private sealed record Item(Guid Id, List<ProductImageSetup.Uploaded> Images);
}

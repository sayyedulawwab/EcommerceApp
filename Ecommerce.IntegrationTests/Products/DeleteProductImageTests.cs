using System.Net;
using Ecommerce.Domain.Products;
using Ecommerce.IntegrationTests.Helpers;
using Ecommerce.IntegrationTests.Infrastructure;

namespace Ecommerce.IntegrationTests.Products;

public sealed class DeleteProductImageTests
{
    private readonly IntegrationTestFactory _factory;

    public DeleteProductImageTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DeleteProductImage_ShouldDeleteTheRowAndTheFile_WhenItExists()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        ProductImageSetup.Uploaded first = await ProductImageSetup.UploadAsync(adminClient, product);
        ProductImageSetup.Uploaded second = await ProductImageSetup.UploadAsync(adminClient, product);

        // Cached before the delete.
        await adminClient.GetStringAsync("/api/v1/products", TestContext.Current.CancellationToken);

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{product.Id.Value}/images/{first.Id}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        ProductImage left = Assert.Single(await ProductImageSetup.ImagesAsync(_factory, product));

        Assert.Equal(second.Id, left.Id.Value);
        Assert.Equal(left.StorageKey, Assert.Single(await ProductImageSetup.FilesAsync(_factory, product)));

        string search = await adminClient.GetStringAsync("/api/v1/products", TestContext.Current.CancellationToken);

        Assert.DoesNotContain(first.Url, search, StringComparison.Ordinal);
        Assert.Contains(second.Url, search, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteProductImage_ShouldKeepNewPicturesLast_WhenTheLastPlaceIsTakenAndOthersAreFree()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);

        using HttpClient adminClient = _factory.CreateAdminClient();

        List<Guid> ids = [];

        for (int i = 0; i < 5; i++)
        {
            ids.Add((await ProductImageSetup.UploadAsync(adminClient, product)).Id);
        }

        // Positions 1, 3 and 5 stay.
        foreach (Guid id in new[] { ids[1], ids[3] })
        {
            HttpResponseMessage deleted = await adminClient.DeleteAsync($"/api/v1/products/{product.Id.Value}/images/{id}", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        // Act
        ProductImageSetup.Uploaded added = await ProductImageSetup.UploadAsync(adminClient, product);

        // Assert
        List<ProductImage> images = await ProductImageSetup.ImagesAsync(_factory, product);

        Assert.Equal([ids[0], ids[2], ids[4], added.Id], images.Select(image => image.Id.Value));
        Assert.Equal([1, 2, 3, 4], images.Select(image => image.Position));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteProductImage_ShouldReturnNotFound_WhenTheProductHasNoSuchPicture(bool belongsToAnotherProduct)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        Product product = await ProductImageSetup.SeedProductAsync(_factory);
        Product other = await ProductImageSetup.SeedProductAsync(_factory, "Mouse");

        using HttpClient adminClient = _factory.CreateAdminClient();

        Guid imageId = belongsToAnotherProduct ? (await ProductImageSetup.UploadAsync(adminClient, other)).Id : Guid.CreateVersion7();

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{product.Id.Value}/images/{imageId}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(belongsToAnotherProduct ? 1 : 0, (await ProductImageSetup.ImagesAsync(_factory, other)).Count);
    }

    [Fact]
    public async Task DeleteProductImage_ShouldReturnBadRequest_WhenAnIdIsEmpty()
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient adminClient = _factory.CreateAdminClient();

        // Act
        HttpResponseMessage response = await adminClient.DeleteAsync($"/api/v1/products/{Guid.CreateVersion7()}/images/{Guid.Empty}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task DeleteProductImage_ShouldBeRefused_WhenTheCallerIsNotAnAdmin(bool signedIn, HttpStatusCode expected)
    {
        // Arrange
        await _factory.ResetDatabaseAsync();

        using HttpClient client = signedIn ? _factory.CreateClientForUser(Guid.NewGuid()) : _factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/api/v1/products/{Guid.CreateVersion7()}/images/{Guid.CreateVersion7()}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }
}

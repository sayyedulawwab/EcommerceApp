using System.Net;
using System.Net.Http.Json;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Helpers;

// What the picture tests share: a product to add pictures to, and a look at the rows and the stored files.
internal static class ProductImageSetup
{
    internal sealed record Uploaded(Guid Id, string Url);

    public static async Task<Product> SeedProductAsync(IntegrationTestFactory factory, string name = "Mechanical Keyboard")
    {
        Category category = CategoryData.Create($"Category of {name}", $"C-{Guid.NewGuid():N}");
        Product product = ProductData.CreateProduct(category.Id, name: name);

        await factory.ExecuteScopeAsync(async sp =>
        {
            ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();

            db.AddRange(category, product);

            await db.SaveChangesAsync();
        });

        return product;
    }

    public static async Task<Uploaded> UploadAsync(HttpClient adminClient, Product product, byte[]? file = null)
    {
        using HttpResponseMessage response = await ImageData.UploadAsync(adminClient, product.Id.Value, file ?? ImageData.Png());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Uploaded? uploaded = await response.Content.ReadFromJsonAsync<Uploaded>(TestContext.Current.CancellationToken);

        Assert.NotNull(uploaded);

        return uploaded;
    }

    // In the order they are shown in.
    public static Task<List<ProductImage>> ImagesAsync(IntegrationTestFactory factory, Product product)
    {
        return factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().ProductImages
            .AsNoTracking()
            .Where(image => image.ProductId == product.Id)
            .OrderBy(image => image.Position)
            .ToListAsync());
    }

    // The keys of the product's files in storage.
    public static async Task<List<string>> FilesAsync(IntegrationTestFactory factory, Product product)
    {
        BlobContainerClient container = factory.Services.GetRequiredService<BlobContainerClient>();

        List<string> keys = [];

        await foreach (BlobItem blob in container.GetBlobsAsync(
            BlobTraits.None, BlobStates.None, $"products/{product.Id.Value}/", TestContext.Current.CancellationToken))
        {
            keys.Add(blob.Name);
        }

        return keys;
    }
}

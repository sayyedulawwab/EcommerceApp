using System.Net;
using System.Net.Http.Json;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Ecommerce.Infrastructure;
using Ecommerce.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.IntegrationTests.Helpers;

// What the shop picture tests share: an upload, and a look at whether a picture's row and file are still there.
internal static class ShopImageSetup
{
    public const string UploadUrl = "/api/v1/admin/shop/content/images";

    internal sealed record Uploaded(Guid Id, string Url);

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, byte[] file)
    {
        using MultipartFormDataContent form = ImageData.Form(file);

        return await client.PostAsync(UploadUrl, form, TestContext.Current.CancellationToken);
    }

    public static async Task<Uploaded> UploadAsync(HttpClient adminClient, byte[]? file = null)
    {
        using HttpResponseMessage response = await PostAsync(adminClient, file ?? ImageData.Png());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Uploaded? uploaded = await response.Content.ReadFromJsonAsync<Uploaded>(TestContext.Current.CancellationToken);

        Assert.NotNull(uploaded);

        return uploaded;
    }

    public static Task<int> CountAsync(IntegrationTestFactory factory)
    {
        return factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().ShopImages.CountAsync());
    }

    public static async Task<bool> HasRowAsync(IntegrationTestFactory factory, Uploaded image)
    {
        return await factory.ExecuteScopeAsync(sp => sp.GetRequiredService<ApplicationDbContext>().ShopImages
            .AsNoTracking()
            .AnyAsync(row => row.Id == new Domain.Shop.ShopImageId(image.Id)));
    }

    public static async Task<int> CountFilesAsync(IntegrationTestFactory factory)
    {
        BlobContainerClient container = factory.Services.GetRequiredService<BlobContainerClient>();

        int count = 0;

        await foreach (BlobItem _ in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, "shop/", TestContext.Current.CancellationToken))
        {
            count++;
        }

        return count;
    }

    public static async Task<bool> HasFileAsync(IntegrationTestFactory factory, Uploaded image)
    {
        BlobContainerClient container = factory.Services.GetRequiredService<BlobContainerClient>();

        return await container.GetBlobClient($"shop/{image.Id}").ExistsAsync(TestContext.Current.CancellationToken);
    }
}

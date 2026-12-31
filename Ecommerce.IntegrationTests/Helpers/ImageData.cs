using System.Net.Http.Headers;

namespace Ecommerce.IntegrationTests.Helpers;

// Files that start like real pictures. The API reads nothing past the first bytes.
internal static class ImageData
{
    public static byte[] Jpeg(int size = 100) => WithStart([0xFF, 0xD8, 0xFF, 0xE0], size);

    public static byte[] Png(int size = 100) => WithStart([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], size);

    public static byte[] Webp(int size = 100) => WithStart([.. "RIFF"u8, 1, 2, 3, 4, .. "WEBP"u8], size);

    // The name and the content type are what a client claims, which the API doesn't trust.
    public static MultipartFormDataContent Form(byte[] file, string fieldName = "file", string fileName = "picture.png", string contentType = "image/png")
    {
#pragma warning disable CA2000 // The form owns its parts and disposes them with itself.
        var content = new ByteArrayContent(file);
#pragma warning restore CA2000
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        return new MultipartFormDataContent { { content, fieldName, fileName } };
    }

    public static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid productId, byte[] file)
    {
        using MultipartFormDataContent form = Form(file);

        return await client.PostAsync($"/api/v1/products/{productId}/images", form, TestContext.Current.CancellationToken);
    }

    private static byte[] WithStart(byte[] start, int size)
    {
        byte[] file = new byte[size];
        start.CopyTo(file, 0);

        return file;
    }
}

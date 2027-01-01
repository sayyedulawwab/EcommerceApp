using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Shared;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Extensions;

// What the addresses that serve or take a picture have in common.
public static class ImageResultExtensions
{
    // The limit of an upload's body: the file's own limit, plus room for the multipart boundaries and part headers
    // around it. A body over it is refused before it is stored. A file between the two gets the TooLarge error of
    // its kind of picture.
    public const int UploadBodyLimit = ImageType.MaxSizeInBytes + 64 * 1024;

    // A picture never changes under its address: replacing one means a new upload with a new ID.
    private const string CacheForever = "public, max-age=31536000, immutable";

    public static FileStreamResult ImageFile(this ControllerBase controller, StoredFile file)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(file);

        // Releases the connection to the storage, also when the response is never written.
        controller.Response.RegisterForDisposeAsync(file);

        // Only on a success: a 404 or a 503 must not be cached for a year.
        controller.Response.Headers.CacheControl = CacheForever;
        controller.Response.Headers.XContentTypeOptions = "nosniff";

        return controller.File(file.Content, file.ContentType);
    }
}

using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products;

// Removes the files of pictures that have no row, or are about to have none.
internal static class ProductImageFiles
{
    // Takes no cancellation token: the row is already gone, so a client that gives up must not leave the file behind.
    // A file that can't be deleted is logged with its key, for removal by hand, and the request is not failed.
    public static async Task DeleteAsync(IFileStorage fileStorage, ILogger logger, string key)
    {
        try
        {
            Result result = await fileStorage.DeleteAsync(key, CancellationToken.None);

            if (result.IsFailure)
            {
                logger.LogWarning("Could not delete the file {StorageKey}: {ErrorCode}. It may still be in storage", key, result.Error.Name);
            }
        }
#pragma warning disable CA1031 // Whatever went wrong, the request has already done its work.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Could not delete the file {StorageKey}. It may still be in storage", key);
        }
    }
}

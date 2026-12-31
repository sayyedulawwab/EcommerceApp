using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products.GetProductImage;

internal sealed class GetProductImageQueryHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    ILogger<GetProductImageQueryHandler> logger)
    : IQueryHandler<GetProductImageQuery, StoredFile>
{
    public async Task<Result<StoredFile>> HandleAsync(GetProductImageQuery request, CancellationToken cancellationToken)
    {
        ProductImage? image = await dbContext.ProductImages
            .AsNoTracking()
            .FirstOrDefaultAsync(image => image.Id == new ProductImageId(request.ImageId), cancellationToken);

        if (image is null)
        {
            return Result.Failure<StoredFile>(ProductImageErrors.NotFound);
        }

        Result<StoredFile> file = await fileStorage.OpenReadAsync(image.StorageKey, cancellationToken);

        if (file.IsFailure)
        {
            if (file.Error != FileStorageErrors.NotFound)
            {
                return file;
            }

            logger.LogWarning("The file {StorageKey} of a picture is missing from storage", image.StorageKey);

            return Result.Failure<StoredFile>(ProductImageErrors.NotFound);
        }

        // The type read from the file's bytes at upload, not whatever storage holds.
        return file.Value with { ContentType = image.ContentType.ContentType };
    }
}

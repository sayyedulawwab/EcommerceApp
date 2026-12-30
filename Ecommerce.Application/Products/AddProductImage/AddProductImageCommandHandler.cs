using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Exceptions;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products.AddProductImage;

internal sealed class AddProductImageCommandHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    TimeProvider timeProvider,
    HybridCache cache,
    ILogger<AddProductImageCommandHandler> logger)
    : ICommandHandler<AddProductImageCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddProductImageCommand request, CancellationToken cancellationToken)
    {
        var productId = new ProductId(request.ProductId);

        if (!await dbContext.Products.AnyAsync(product => product.Id == productId, cancellationToken))
        {
            return Result.Failure<Guid>(ProductErrors.NotFound);
        }

        Result<ImageType> type = ImageType.Detect(request.File);

        if (type.IsFailure)
        {
            return Result.Failure<Guid>(ValidationError.Collect(type));
        }

        // Tracked: Create moves them up when it needs room after the last one.
        List<ProductImage> existing = await dbContext.ProductImages
            .Where(image => image.ProductId == productId)
            .ToListAsync(cancellationToken);

        Result<ProductImage> created = ProductImage.Create(productId, type.Value, request.File.Length, existing, timeProvider.GetUtcNow().UtcDateTime);

        if (created.IsFailure)
        {
            return Result.Failure<Guid>(created.Error);
        }

        ProductImage newImage = created.Value;

        // The file first, then the row: a row never points at a file that was not stored. A save that fails or throws
        // may still have stored it, so every way out without a saved row deletes it.
        bool saved = false;

        try
        {
            Result stored = await fileStorage.SaveAsync(newImage.StorageKey, request.File, newImage.ContentType.ContentType, cancellationToken);

            if (stored.IsFailure)
            {
                return Result.Failure<Guid>(stored.Error);
            }

            dbContext.ProductImages.Add(newImage);

            Result row = await SaveRowAsync(newImage);

            if (row.IsFailure)
            {
                return Result.Failure<Guid>(row.Error);
            }

            saved = true;
        }
        finally
        {
            if (!saved)
            {
                await ProductImageFiles.DeleteAsync(fileStorage, logger, newImage.StorageKey);
            }
        }

        await ProductCache.ClearAsync(cache, logger, CancellationToken.None);

        return newImage.Id.Value;
    }

    // Takes no cancellation token, nor does the cache clear after it: with the file stored, a client that leaves must
    // not make a committed row lose its file or leave the cached list without the picture.
    private async Task<Result> SaveRowAsync(ProductImage newImage)
    {
        try
        {
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return Result.Success();
        }
        catch (UniqueConstraintException)
        {
            // Another upload took the position first. If that filled the last place, say so.
            int count = await dbContext.ProductImages.CountAsync(image => image.ProductId == newImage.ProductId, CancellationToken.None);

            return Result.Failure(count >= ProductImage.MaxPerProduct ? ProductImageErrors.LimitReached : ProductImageErrors.PositionTaken);
        }
        catch (DbUpdateException)
        {
            // The product was deleted after the check above.
            if (!await dbContext.Products.AnyAsync(product => product.Id == newImage.ProductId, CancellationToken.None))
            {
                return Result.Failure(ProductErrors.NotFound);
            }

            throw;
        }
    }
}

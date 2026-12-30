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

        // The file first, then the row: a row never points at a file that was not stored. A storage call that fails or
        // throws may still have stored the file, so it is deleted.
        bool stored = false;

        try
        {
            Result file = await fileStorage.SaveAsync(newImage.StorageKey, request.File, newImage.ContentType.ContentType, cancellationToken);

            if (file.IsFailure)
            {
                return Result.Failure<Guid>(file.Error);
            }

            stored = true;
        }
        finally
        {
            if (!stored)
            {
                await DeleteFileAsync(newImage);
            }
        }

        Result row = await SaveRowAsync(newImage);

        if (row.IsFailure)
        {
            return Result.Failure<Guid>(row.Error);
        }

        await ProductCache.ClearAsync(cache, logger, CancellationToken.None);

        return newImage.Id.Value;
    }

    // Saves the row of a stored file, and deletes the file when there is certainly no row.
    // Takes no cancellation token, nor does the cache clear after it: with the file stored, a client that leaves must
    // not make a committed row lose its file or leave the cached list without the picture.
    private async Task<Result> SaveRowAsync(ProductImage newImage)
    {
        try
        {
            dbContext.ProductImages.Add(newImage);
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return Result.Success();
        }
        catch (UniqueConstraintException)
        {
            // Another upload took the position first. If that filled the last place, say so.
            await DeleteFileAsync(newImage);

            int count = await dbContext.ProductImages.CountAsync(image => image.ProductId == newImage.ProductId, CancellationToken.None);

            return Result.Failure(count >= ProductImage.MaxPerProduct ? ProductImageErrors.LimitReached : ProductImageErrors.PositionTaken);
        }
        catch (Exception exception)
        {
            // PostgreSQL may have committed the row although its answer was lost.
            bool? rowExists = await RowExistsAsync(newImage);

            if (rowExists == true)
            {
                logger.LogWarning(exception, "Saving the picture {StorageKey} failed, but its row was saved", newImage.StorageKey);

                return Result.Success();
            }

            if (rowExists == false)
            {
                await DeleteFileAsync(newImage);

                // The product was deleted after the check above.
                if (!await dbContext.Products.AnyAsync(product => product.Id == newImage.ProductId, CancellationToken.None))
                {
                    return Result.Failure(ProductErrors.NotFound);
                }
            }

            throw;
        }
    }

    // Null when the database can't say. The file then stays: a row may point at it.
    private async Task<bool?> RowExistsAsync(ProductImage newImage)
    {
        try
        {
            return await dbContext.ProductImages.AsNoTracking().AnyAsync(image => image.Id == newImage.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // Whatever went wrong, the save's own exception is the one to report.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Could not check whether a picture was saved. Its file {StorageKey} stays in storage", newImage.StorageKey);

            return null;
        }
    }

    private Task DeleteFileAsync(ProductImage newImage)
    {
        return ProductImageFiles.DeleteAsync(fileStorage, logger, newImage.StorageKey);
    }
}

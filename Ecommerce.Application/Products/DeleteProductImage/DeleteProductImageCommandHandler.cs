using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products.DeleteProductImage;

internal sealed class DeleteProductImageCommandHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    HybridCache cache,
    ILogger<DeleteProductImageCommandHandler> logger)
    : ICommandHandler<DeleteProductImageCommand>
{
    public async Task<Result> HandleAsync(DeleteProductImageCommand request, CancellationToken cancellationToken)
    {
        ProductImage? image = await dbContext.ProductImages.FirstOrDefaultAsync(
            image => image.Id == new ProductImageId(request.ImageId) && image.ProductId == new ProductId(request.ProductId),
            cancellationToken);

        if (image is null)
        {
            return Result.Failure(ProductImageErrors.NotFound);
        }

        dbContext.ProductImages.Remove(image);

        await dbContext.SaveChangesAsync(cancellationToken);

        // The row is gone, so what follows runs even if the client stops waiting.
        await ProductCache.ClearAsync(cache, logger, CancellationToken.None);
        await ProductImageFiles.DeleteAsync(fileStorage, logger, image.StorageKey);

        return Result.Success();
    }
}

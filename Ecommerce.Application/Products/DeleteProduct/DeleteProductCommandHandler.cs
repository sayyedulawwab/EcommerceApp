using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Products.DeleteProduct;
internal sealed class DeleteProductCommandHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    HybridCache cache,
    ILogger<DeleteProductCommandHandler> logger)
    : ICommandHandler<DeleteProductCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(DeleteProductCommand request, CancellationToken cancellationToken)
    {
        Product? product = await dbContext.Products.FirstOrDefaultAsync(product => product.Id == new ProductId(request.Id), cancellationToken);

        if (product is null)
        {
            return Result.Failure<Guid>(ProductErrors.NotFound);
        }

        if (await HasOrdersAsync(product.Id, cancellationToken))
        {
            return Result.Failure<Guid>(ProductErrors.HasOrders);
        }

        // The database deletes the pictures' rows with the product, so their keys are read first.
        // Accepted: a picture added between this read and the delete leaves its file in storage.
        List<string> imageKeys = await dbContext.ProductImages
            .Where(image => image.ProductId == product.Id)
            .Select(image => image.StorageKey)
            .ToListAsync(cancellationToken);

        dbContext.Products.Remove(product);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // An order placed between the check and the delete hits the foreign key. Report it as the same conflict.
            if (await HasOrdersAsync(product.Id, cancellationToken))
            {
                return Result.Failure<Guid>(ProductErrors.HasOrders);
            }

            throw;
        }

        // The rows are gone, so what follows runs even if the client stops waiting.
        await ProductCache.ClearAsync(cache, logger, CancellationToken.None);

        // All at once: while storage is down, the request waits for one delete's time limit, not five.
        await Task.WhenAll(imageKeys.Select(key => ProductImageFiles.DeleteAsync(fileStorage, logger, key)));

        return product.Id.Value;
    }

    private Task<bool> HasOrdersAsync(ProductId productId, CancellationToken cancellationToken)
    {
        return dbContext.Orders.AnyAsync(order => order.OrderItems.Any(item => item.ProductId == productId), cancellationToken);
    }
}

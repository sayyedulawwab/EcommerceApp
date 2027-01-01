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

        return await ImageFiles.OpenAsync(fileStorage, logger, image.StorageKey, image.ContentType, ProductImageErrors.NotFound, cancellationToken);
    }
}

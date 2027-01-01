using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Shop.GetShopImage;

internal sealed class GetShopImageQueryHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    ILogger<GetShopImageQueryHandler> logger)
    : IQueryHandler<GetShopImageQuery, StoredFile>
{
    public async Task<Result<StoredFile>> HandleAsync(GetShopImageQuery request, CancellationToken cancellationToken)
    {
        ShopImage? image = await dbContext.ShopImages
            .AsNoTracking()
            .FirstOrDefaultAsync(image => image.Id == new ShopImageId(request.ImageId), cancellationToken);

        if (image is null)
        {
            return Result.Failure<StoredFile>(ShopImageErrors.NotFound);
        }

        return await ImageFiles.OpenAsync(fileStorage, logger, image.StorageKey, image.ContentType, ShopImageErrors.NotFound, cancellationToken);
    }
}

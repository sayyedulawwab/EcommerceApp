using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Shop.AddShopImage;

internal sealed class AddShopImageCommandHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    TimeProvider timeProvider,
    ILogger<AddShopImageCommandHandler> logger)
    : ICommandHandler<AddShopImageCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddShopImageCommand request, CancellationToken cancellationToken)
    {
        Result<ImageType> type = ImageType.Detect(request.File);

        if (type.IsFailure)
        {
            return Result.Failure<Guid>(ValidationError.Collect(type));
        }

        Result<ShopImage> created = ShopImage.Create(type.Value, request.File.Length, timeProvider.GetUtcNow().UtcDateTime);

        if (created.IsFailure)
        {
            return Result.Failure<Guid>(created.Error);
        }

        ShopImage image = created.Value;

        Result file = await ImageFiles.StoreAsync(fileStorage, logger, image.StorageKey, request.File, image.ContentType, cancellationToken);

        if (file.IsFailure)
        {
            return Result.Failure<Guid>(file.Error);
        }

        ImageFiles.RowFailure? failure = await ImageFiles.TrySaveRowAsync(
            fileStorage,
            logger,
            image.StorageKey,
            async () =>
            {
                dbContext.ShopImages.Add(image);
                await dbContext.SaveChangesAsync(CancellationToken.None);
            },
            () => dbContext.ShopImages.AsNoTracking().AnyAsync(row => row.Id == image.Id, CancellationToken.None));

        failure?.Cause.Throw();

        return image.Id.Value;
    }
}

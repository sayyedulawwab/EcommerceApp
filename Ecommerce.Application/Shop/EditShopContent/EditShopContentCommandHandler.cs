using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Exceptions;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Application.Shop.EditShopContent;
internal sealed class EditShopContentCommandHandler(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    TimeProvider timeProvider,
    ILogger<EditShopContentCommandHandler> logger)
    : ICommandHandler<EditShopContentCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(EditShopContentCommand request, CancellationToken cancellationToken)
    {
        // Looked up before the content is read. A save that removes one of these pictures also changes the version,
        // so when a picture is missing because of such a save, the version check below says so.
        List<Error> missing = request.OpeningPicture is null ? [] : await FindMissingAsync(request.OpeningPicture, cancellationToken);

        // The database comes with the row, so a missing one is a bug and throws.
        ShopContent content = await dbContext.ShopContent.SingleAsync(cancellationToken);

        if (content.IsChangedSince(request.Version))
        {
            return Result.Failure<Guid>(ShopContentErrors.Changed);
        }

        if (missing.Count > 0)
        {
            return Result.Failure<Guid>(new ValidationError(missing));
        }

        Result<ShopName> name = ShopName.Create(request.Name);
        Result<ShopHeadline> headline = ShopHeadline.Create(request.Headline);
        Result<ShopFooterText> footerText = ShopFooterText.Create(request.FooterText);
        Result<ShopPage> aboutPage = ShopPage.Create(request.AboutPage);
        Result<ShopPage> deliveryPage = ShopPage.Create(request.DeliveryPage);
        Result<ShopPage> returnsPage = ShopPage.Create(request.ReturnsPage);
        Result<OpeningPicture>? openingPicture = request.OpeningPicture is null ? null : CreateOpeningPicture(request.OpeningPicture);

        if (name.IsFailure || headline.IsFailure || footerText.IsFailure || aboutPage.IsFailure || deliveryPage.IsFailure || returnsPage.IsFailure || openingPicture is { IsFailure: true })
        {
            Result[] results = [name, headline, footerText, aboutPage, deliveryPage, returnsPage, openingPicture ?? Result.Success()];

            return Result.Failure<Guid>(ValidationError.Collect(results));
        }

        List<ShopImageId?> usedBefore = [content.OpeningImageId, content.OpeningPhoneImageId];

        Result updateResult = ShopContent.Update(
            content,
            name.Value,
            headline.Value,
            footerText.Value,
            aboutPage.Value,
            deliveryPage.Value,
            returnsPage.Value,
            openingPicture?.Value,
            request.Version,
            timeProvider.GetUtcNow().UtcDateTime);

        if (updateResult.IsFailure)
        {
            return Result.Failure<Guid>(updateResult.Error);
        }

        // A picture that moved from one place to the other is still used.
        List<ShopImageId> unused =
        [
            .. usedBefore
                .Except([content.OpeningImageId, content.OpeningPhoneImageId])
                .OfType<ShopImageId>()
        ];

        List<ShopImage> removed = unused.Count == 0
            ? []
            : await dbContext.ShopImages.Where(image => unused.Contains(image.Id)).ToListAsync(cancellationToken);

        // Their rows go in the same transaction as the content that stops using them, so a save that fails or loses
        // the race removes nothing, and no later save can use a picture that is going.
        dbContext.ShopImages.RemoveRange(removed);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // Another save got there between the read above and this one.
            return Result.Failure<Guid>(ShopContentErrors.Changed);
        }

        // The rows are gone, so the files go even if the client stops waiting.
        await Task.WhenAll(removed.Select(image => ImageFiles.DeleteAsync(fileStorage, logger, image.StorageKey)));

        return content.Id.Value;
    }

    // One error for each picture or product the request names that doesn't exist, under the request's field name.
    private async Task<List<Error>> FindMissingAsync(OpeningPictureItem picture, CancellationToken cancellationToken)
    {
        List<ShopImageId> imageIds = [new ShopImageId(picture.ImageId)];

        if (picture.PhoneImageId is { } phoneImageId)
        {
            imageIds.Add(new ShopImageId(phoneImageId));
        }

        List<ShopImageId> images = await dbContext.ShopImages
            .Where(image => imageIds.Contains(image.Id))
            .Select(image => image.Id)
            .ToListAsync(cancellationToken);

        List<ProductId> productIds = [.. picture.Tags.Select(tag => new ProductId(tag.ProductId))];

        List<ProductId> products = await dbContext.Products
            .Where(product => productIds.Contains(product.Id))
            .Select(product => product.Id)
            .ToListAsync(cancellationToken);

        List<Error> errors = [];

        if (!images.Contains(new ShopImageId(picture.ImageId)))
        {
            errors.Add(Error.BadRequest("OpeningPicture.ImageId", "There is no uploaded picture with this id"));
        }

        if (picture.PhoneImageId is { } id && !images.Contains(new ShopImageId(id)))
        {
            errors.Add(Error.BadRequest("OpeningPicture.PhoneImageId", "There is no uploaded picture with this id"));
        }

        for (int index = 0; index < productIds.Count; index++)
        {
            if (!products.Contains(productIds[index]))
            {
                errors.Add(Error.BadRequest($"OpeningPicture.Tags[{index}].ProductId", "There is no product with this id"));
            }
        }

        return errors;
    }

    private static Result<OpeningPicture> CreateOpeningPicture(OpeningPictureItem picture)
    {
        return OpeningPicture.Create(
            new ShopImageId(picture.ImageId),
            picture.PhoneImageId is { } phoneImageId ? new ShopImageId(phoneImageId) : null,
            [.. picture.Tags.Select(tag => new PriceTag(new ProductId(tag.ProductId), tag.X, tag.Y, tag.PhoneX, tag.PhoneY))]);
    }
}

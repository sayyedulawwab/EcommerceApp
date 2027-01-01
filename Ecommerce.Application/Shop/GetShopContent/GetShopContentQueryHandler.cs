using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Shop.GetShopContent;
internal sealed class GetShopContentQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetShopContentQuery, ShopContentResponse>
{
    public async Task<Result<ShopContentResponse>> HandleAsync(GetShopContentQuery request, CancellationToken cancellationToken)
    {
        // The database comes with the row, so a missing one is a bug and throws.
        ShopContent content = await dbContext.ShopContent.AsNoTracking().SingleAsync(cancellationToken);

        return new ShopContentResponse()
        {
            Name = content.Name.Value,
            Headline = content.Headline.Value,
            FooterText = content.FooterText.Value,
            AboutPage = content.AboutPage.Value,
            DeliveryPage = content.DeliveryPage.Value,
            ReturnsPage = content.ReturnsPage.Value,
            OpeningPicture = await GetOpeningPictureAsync(content, cancellationToken),
            Version = content.Version
        };
    }

    // The pictures' addresses come from their ids: file storage is not asked, so the content is read while it is down.
    private async Task<OpeningPictureResponse?> GetOpeningPictureAsync(ShopContent content, CancellationToken cancellationToken)
    {
        if (content.OpeningImageId is null)
        {
            return null;
        }

        // One query for all the tagged products.
        List<ProductId> productIds = [.. content.OpeningTags.Select(tag => tag.ProductId)];

        Dictionary<ProductId, Product> products = await dbContext.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        return new OpeningPictureResponse()
        {
            Image = new ShopImageResponse { Id = content.OpeningImageId.Value },
            PhoneImage = content.OpeningPhoneImageId is null ? null : new ShopImageResponse { Id = content.OpeningPhoneImageId.Value },
            // A tag whose product was deleted is left out.
            Tags =
            [
                .. content.OpeningTags
                    .Where(tag => products.ContainsKey(tag.ProductId))
                    .Select(tag => new PriceTagResponse
                    {
                        ProductId = tag.ProductId.Value,
                        Name = products[tag.ProductId].Name.Value,
                        PriceBdt = products[tag.ProductId].Prices?.Bdt,
                        PriceUsd = products[tag.ProductId].Prices?.Usd,
                        X = tag.X,
                        Y = tag.Y,
                        PhoneX = tag.PhoneX,
                        PhoneY = tag.PhoneY
                    })
            ]
        };
    }
}

using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Domain.Abstractions;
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
            Version = content.Version
        };
    }
}

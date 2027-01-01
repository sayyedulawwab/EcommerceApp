using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Exceptions;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shop;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Shop.EditShopContent;
internal sealed class EditShopContentCommandHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider)
    : ICommandHandler<EditShopContentCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(EditShopContentCommand request, CancellationToken cancellationToken)
    {
        // The database comes with the row, so a missing one is a bug and throws.
        ShopContent content = await dbContext.ShopContent.SingleAsync(cancellationToken);

        Result<ShopName> name = ShopName.Create(request.Name);
        Result<ShopHeadline> headline = ShopHeadline.Create(request.Headline);
        Result<ShopFooterText> footerText = ShopFooterText.Create(request.FooterText);
        Result<ShopPage> aboutPage = ShopPage.Create(request.AboutPage);
        Result<ShopPage> deliveryPage = ShopPage.Create(request.DeliveryPage);
        Result<ShopPage> returnsPage = ShopPage.Create(request.ReturnsPage);

        if (name.IsFailure || headline.IsFailure || footerText.IsFailure || aboutPage.IsFailure || deliveryPage.IsFailure || returnsPage.IsFailure)
        {
            return Result.Failure<Guid>(ValidationError.Collect(name, headline, footerText, aboutPage, deliveryPage, returnsPage));
        }

        Result updateResult = ShopContent.Update(
            content,
            name.Value,
            headline.Value,
            footerText.Value,
            aboutPage.Value,
            deliveryPage.Value,
            returnsPage.Value,
            request.Version,
            timeProvider.GetUtcNow().UtcDateTime);

        if (updateResult.IsFailure)
        {
            return Result.Failure<Guid>(updateResult.Error);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // Another save got there between the read above and this one.
            return Result.Failure<Guid>(ShopContentErrors.Changed);
        }

        return content.Id.Value;
    }
}

namespace Ecommerce.Application.Shop.EditShopContent;

public record OpeningPictureItem(Guid ImageId, Guid? PhoneImageId, List<PriceTagItem> Tags);

public record PriceTagItem(Guid ProductId, decimal X, decimal Y, decimal? PhoneX, decimal? PhoneY);

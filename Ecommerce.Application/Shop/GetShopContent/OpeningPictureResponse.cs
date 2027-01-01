namespace Ecommerce.Application.Shop.GetShopContent;

public sealed class OpeningPictureResponse
{
    public required ShopImageResponse Image { get; init; }
    public ShopImageResponse? PhoneImage { get; init; }
    public List<PriceTagResponse> Tags { get; init; } = [];
}

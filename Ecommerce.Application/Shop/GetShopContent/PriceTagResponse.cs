namespace Ecommerce.Application.Shop.GetShopContent;

public sealed class PriceTagResponse
{
    public Guid ProductId { get; init; }
    // The name and the prices are the product's now. A price is null when it has none in that market.
    public required string Name { get; init; }
    public decimal? PriceBdt { get; init; }
    public decimal? PriceUsd { get; init; }
    // The position, in percent of the picture. PhoneX and PhoneY are set when there is a phone picture.
    public decimal X { get; init; }
    public decimal Y { get; init; }
    public decimal? PhoneX { get; init; }
    public decimal? PhoneY { get; init; }
}

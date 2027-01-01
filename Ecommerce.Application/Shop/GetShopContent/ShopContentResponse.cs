namespace Ecommerce.Application.Shop.GetShopContent;

public sealed class ShopContentResponse
{
    public required string Name { get; init; }
    public required string Headline { get; init; }
    public required string FooterText { get; init; }
    // The pages are Markdown.
    public required string AboutPage { get; init; }
    public required string DeliveryPage { get; init; }
    public required string ReturnsPage { get; init; }
    // Null when the home page has none.
    public OpeningPictureResponse? OpeningPicture { get; init; }
    // Send it back when saving: a save with an old one is refused.
    public uint Version { get; init; }
}

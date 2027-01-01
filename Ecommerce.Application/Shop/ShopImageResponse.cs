namespace Ecommerce.Application.Shop;

public sealed class ShopImageResponse
{
    public Guid Id { get; init; }

    // Relative to the API's origin, which the frontend is served from too.
    public Uri Url => new($"/api/v1/shop/content/images/{Id}", UriKind.Relative);
}

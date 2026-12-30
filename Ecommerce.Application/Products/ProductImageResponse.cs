namespace Ecommerce.Application.Products;

public sealed class ProductImageResponse
{
    public Guid Id { get; init; }

    // Relative to the API's origin, which the frontend is served from too.
    public Uri Url => new($"/api/v1/product-images/{Id}", UriKind.Relative);
}

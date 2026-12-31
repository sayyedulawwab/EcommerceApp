namespace Ecommerce.Application.Products.GetProductFilters;

// One specification name of a category's products, such as Colour, and the values it has.
public sealed class ProductFilterResponse
{
    public required string Name { get; init; }
    public required List<ProductFilterValueResponse> Values { get; init; }
}

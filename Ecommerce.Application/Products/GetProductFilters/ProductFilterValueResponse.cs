namespace Ecommerce.Application.Products.GetProductFilters;

public sealed class ProductFilterValueResponse
{
    public required string Value { get; init; }
    // The number of products that have this value.
    public required long Count { get; init; }
}

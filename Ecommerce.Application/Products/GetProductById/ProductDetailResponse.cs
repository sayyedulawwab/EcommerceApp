using Ecommerce.Application.Reviews;

namespace Ecommerce.Application.Products.GetProductById;

// One product by its ID. The list uses ProductResponse, which has no specifications.
public sealed class ProductDetailResponse
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public decimal? PriceBdt { get; init; }
    public decimal? PriceUsd { get; init; }
    public int Quantity { get; init; }
    public DateTime CreatedOnUtc { get; init; }
    public DateTime? UpdatedOnUtc { get; init; }
    public Guid CategoryId { get; init; }
    public List<ProductSpecificationResponse> Specifications { get; init; } = [];
    // In upload order: the first one is the main picture.
    public List<ProductImageResponse> Images { get; init; } = [];
    public List<ReviewResponse> Reviews { get; init; } = [];
}

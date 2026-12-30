using System.Text.Json.Serialization;

namespace Ecommerce.API.Controllers.Products;

public record EditProductRequest
{
    [JsonRequired] public required string Name { get; init; }
    [JsonRequired] public required string Description { get; init; }
    // Both prices must be sent, each may be null: a forgotten field would otherwise stop sales in a market.
    [JsonRequired] public decimal? PriceBdt { get; init; }
    [JsonRequired] public decimal? PriceUsd { get; init; }
    [JsonRequired] public int Quantity { get; init; }
    // The stock the product had when it was loaded. The edit is refused when it has changed since.
    [JsonRequired] public int ExpectedQuantity { get; init; }
    [JsonRequired] public Guid CategoryId { get; init; }
    // Optional: left out or null saves an empty list, so send the current list to keep it.
    public List<ProductSpecificationRequest>? Specifications { get; init; }
}

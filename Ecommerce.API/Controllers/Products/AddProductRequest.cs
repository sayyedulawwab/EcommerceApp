using System.Text.Json.Serialization;

namespace Ecommerce.API.Controllers.Products;

public record AddProductRequest
{
    [JsonRequired] public required string Name { get; init; }
    [JsonRequired] public required string Description { get; init; }
    // Both prices must be sent, each may be null: a forgotten field would otherwise stop sales in a market.
    [JsonRequired] public decimal? PriceBdt { get; init; }
    [JsonRequired] public decimal? PriceUsd { get; init; }
    [JsonRequired] public int Quantity { get; init; }
    [JsonRequired] public Guid CategoryId { get; init; }
    // Optional: left out or null saves an empty list.
    public List<ProductSpecificationRequest>? Specifications { get; init; }
}

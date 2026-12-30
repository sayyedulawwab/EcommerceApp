using Ecommerce.Domain.Shared;

namespace Ecommerce.Application.Shop;

// Bound from the "Shop" section. ShopOptionsValidator stops the start when a market has no usable fee.
public sealed class ShopOptions
{
    public const string SectionName = "Shop";

    // By market name. Case doesn't matter, as in the rest of the configuration.
    public Dictionary<string, decimal?> DeliveryFees { get; } = new(StringComparer.OrdinalIgnoreCase);

    public decimal DeliveryFeeFor(Market market) => DeliveryFees[market.Name].GetValueOrDefault();
}

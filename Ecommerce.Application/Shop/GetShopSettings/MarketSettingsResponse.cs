namespace Ecommerce.Application.Shop.GetShopSettings;

public sealed class MarketSettingsResponse
{
    public required string Market { get; init; }
    public required string Currency { get; init; }
    public decimal DeliveryFee { get; init; }
    public List<string> PaymentMethods { get; init; } = [];
}

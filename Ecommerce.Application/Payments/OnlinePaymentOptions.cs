using Ecommerce.Domain.Shared;

namespace Ecommerce.Application.Payments;

// Bound from the "Payments" section. Every setting is optional.
public sealed class OnlinePaymentOptions
{
    public const string SectionName = "Payments";

    // Where customers reach the shop, such as https://shop.example.com. The shop serves the API under the same
    // address, so the gateway sends the browser and its notices there too.
    public Uri? ShopUrl { get; init; }

    // The smallest total that can be paid online, per currency.
    public decimal? MinimumAmountBdt { get; init; }
    public decimal? MinimumAmountUsd { get; init; }

    // How long after an order is placed a payment can still be started, and how long an order nobody pays is kept
    // after it was placed or its latest payment started.
    public int WindowMinutes { get; init; } = 30;

    public decimal MinimumFor(Market market) =>
        market.Currency == Currency.Usd ? MinimumAmountUsd ?? 1m : MinimumAmountBdt ?? 10m;

    // The address of a page of the shop, or of an address the shop passes on to the API.
    public string ShopAddress(string path) => new Uri(ShopUrl!, path).AbsoluteUri;
}

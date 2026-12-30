using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Application.Shop;

// The one answer to "how can this market pay?", so what the shop shows and what it accepts can't differ.
// Online is offered nowhere until a payment gateway is connected.
internal static class MarketPaymentMethods
{
    public static IReadOnlyList<PaymentMethod> For(Market market) =>
        market == Market.Bangladesh ? [PaymentMethod.CashOnDelivery] : [];
}

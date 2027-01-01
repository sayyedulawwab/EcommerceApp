using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Application.Shop;

// The one answer to "how can this market pay?", so what the shop shows and what it accepts can't differ.
// Cash on delivery is only for Bangladesh; online payment is for every market, when a gateway is set up.
internal static class MarketPaymentMethods
{
    public static IReadOnlyList<PaymentMethod> For(Market market, bool onlineAvailable)
    {
        List<PaymentMethod> methods = [];

        if (market == Market.Bangladesh)
        {
            methods.Add(PaymentMethod.CashOnDelivery);
        }

        if (onlineAvailable)
        {
            methods.Add(PaymentMethod.Online);
        }

        return methods;
    }
}

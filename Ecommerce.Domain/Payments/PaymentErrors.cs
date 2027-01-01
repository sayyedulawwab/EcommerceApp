using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Payments;

public static class PaymentErrors
{
    // Without a gateway in the settings, the online payment addresses answer as if they weren't there.
    public static readonly Error NotAvailable = new(
        "Payment.NotAvailable",
        "Online payment isn't set up here",
        HttpStatusCode.NotFound);

    public static readonly Error GatewayUnavailable = new(
        "Payment.GatewayUnavailable",
        "The payment page couldn't be opened. Your order is saved: try again in a moment",
        HttpStatusCode.ServiceUnavailable);
}

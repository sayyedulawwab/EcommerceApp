using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Payments;

public static class PaymentErrors
{
    public static readonly Error NotFound = new(
        "Payment.NotFound",
        "The payment with the specified identifier was not found",
        HttpStatusCode.NotFound);

    // Without a gateway in the settings, the online payment addresses answer as if they weren't there.
    public static readonly Error NotAvailable = new(
        "Payment.NotAvailable",
        "Online payment isn't set up here",
        HttpStatusCode.NotFound);

    public static readonly Error GatewayUnavailable = new(
        "Payment.GatewayUnavailable",
        "The payment page couldn't be opened. Your order is saved: try again in a moment",
        HttpStatusCode.ServiceUnavailable);

    public static readonly Error NoAttentionNeeded = new(
        "Payment.NoAttentionNeeded",
        "This payment doesn't need attention, so there is nothing to record",
        HttpStatusCode.Conflict);

    public static readonly Error CannotAccept = new(
        "Payment.CannotAccept",
        "Only a payment held as risky can be accepted. Refund this one",
        HttpStatusCode.Conflict);
}

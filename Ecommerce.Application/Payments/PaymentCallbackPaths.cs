namespace Ecommerce.Application.Payments;

// The two addresses the payment gateway calls: the gateway is told about them when a payment is started.
public static class PaymentCallbackPaths
{
    public const string Return = "/api/v1/payments/sslcommerz/return";
    public const string Notice = "/api/v1/payments/sslcommerz/ipn";
}

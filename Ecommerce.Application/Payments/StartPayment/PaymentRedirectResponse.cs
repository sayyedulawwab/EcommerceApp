namespace Ecommerce.Application.Payments.StartPayment;

public sealed class PaymentRedirectResponse
{
    // The gateway's payment page. The client sends the browser there.
    public required Uri RedirectUrl { get; init; }
}

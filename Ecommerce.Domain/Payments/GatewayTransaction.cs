namespace Ecommerce.Domain.Payments;

public enum GatewayState
{
    Paid,
    Failed,
    Cancelled,
    // Not finished, or an answer this app doesn't know.
    Open,
}

// What the payment gateway says about one try to pay under a payment's reference. Amount and Currency are what
// was asked for there, and are null when the answer didn't say.
public sealed record GatewayTransaction(GatewayState State, decimal? Amount, string? Currency, bool IsRisky, string? GatewayId);

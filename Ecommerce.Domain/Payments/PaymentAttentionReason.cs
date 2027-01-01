namespace Ecommerce.Domain.Payments;

// Why a payment needs an admin. Stored as numbers.
public enum PaymentAttentionReason
{
    // Paid after the order was cancelled.
    LatePayment = 1,
    // A second successful payment of one order.
    DuplicatePayment = 2,
    // The amount or the currency isn't the one asked for.
    AmountMismatch = 3,
    // The gateway flagged it as risky.
    RiskHold = 4,
}

namespace Ecommerce.Domain.Payments;

// Stored as numbers. A cash delivery sets Succeeded. An online attempt is Pending until the gateway's answer
// about it says otherwise; nothing sets Refunded yet.
public enum PaymentStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Cancelled = 4,
    NeedsAttention = 5,
    Refunded = 6,
}

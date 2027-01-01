namespace Ecommerce.Domain.Payments;

// Stored as numbers. Only Succeeded is set so far, by a cash delivery; the others belong to online payments.
public enum PaymentStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Cancelled = 4,
    NeedsAttention = 5,
    Refunded = 6,
}

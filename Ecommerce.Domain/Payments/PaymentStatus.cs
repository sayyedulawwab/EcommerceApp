namespace Ecommerce.Domain.Payments;

// Stored as numbers. A cash delivery sets Succeeded. An online attempt is Pending until the gateway's answer
// about it says otherwise. An admin ends NeedsAttention: Refunded, or Succeeded for a risky payment taken as good.
public enum PaymentStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Cancelled = 4,
    NeedsAttention = 5,
    Refunded = 6,
}

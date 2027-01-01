namespace Ecommerce.Domain.Payments;

// Stored as numbers. A cash delivery sets Succeeded. An online attempt is Pending, or Failed when no payment
// page could be opened; nothing sets the others yet.
public enum PaymentStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3,
    Cancelled = 4,
    NeedsAttention = 5,
    Refunded = 6,
}

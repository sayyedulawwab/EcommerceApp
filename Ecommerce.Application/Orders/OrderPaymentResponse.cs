namespace Ecommerce.Application.Orders;

public sealed class OrderPaymentResponse
{
    public Guid Id { get; init; }
    public required string Status { get; init; }
    // Why an admin had to look at the payment. Null for a payment that never needed one, and for a customer:
    // the status NeedsAttention already says that the shop is looking at it.
    public string? Reason { get; init; }
    // The gateway's id, to find the payment in its panel. Null for cash, and for a customer.
    public string? GatewayId { get; init; }
    // What the admin who closed the payment wrote. Null for a payment no admin closed, and for a customer.
    public string? Note { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public DateTime CreatedOnUtc { get; init; }
}

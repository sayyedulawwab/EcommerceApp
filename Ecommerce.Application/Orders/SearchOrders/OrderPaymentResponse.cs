namespace Ecommerce.Application.Orders.SearchOrders;

public sealed class OrderPaymentResponse
{
    public Guid Id { get; init; }
    public required string Status { get; init; }
    // Why an admin had to look at the payment. Null for a payment that never needed one.
    public string? Reason { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public DateTime CreatedOnUtc { get; init; }
}

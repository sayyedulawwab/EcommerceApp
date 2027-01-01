namespace Ecommerce.Application.Orders.SearchOrders;

public sealed class OrderResponse
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public List<OrderItemResponse> OrderItems { get; init; } = [];
    public decimal TotalPriceAmount { get; init; }
    public required string TotalPriceCurrency { get; init; }
    public decimal DiscountAmount { get; init; }
    public required string Market { get; init; }
    public required string PaymentMethod { get; init; }
    // In TotalPriceCurrency.
    public decimal DeliveryFee { get; init; }
    // Null for an order placed before orders had an address.
    public OrderAddressResponse? Address { get; init; }
    public required string Status { get; init; }
    public DateTime CreatedOnUtc { get; init; }
    // Each is null until the order reaches that point.
    public DateTime? PaidOnUtc { get; init; }
    public DateTime? PackedOnUtc { get; init; }
    public DateTime? ShippedOnUtc { get; init; }
    public DateTime? DeliveredOnUtc { get; init; }
    public DateTime? CancelledOnUtc { get; init; }
    // Oldest first. A cash order has none until it is delivered.
    public List<OrderPaymentResponse> Payments { get; init; } = [];
}

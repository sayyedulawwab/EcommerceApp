namespace Ecommerce.Application.Orders.GetOrderQuote;

public sealed class OrderQuoteResponse
{
    public List<OrderQuoteLineResponse> Lines { get; init; } = [];
    public decimal Subtotal { get; init; }
    public decimal Discount { get; init; }
    public decimal DeliveryFee { get; init; }
    public decimal Total { get; init; }
    public required string Currency { get; init; }
    public List<OrderQuoteProblemResponse> Problems { get; init; } = [];
}

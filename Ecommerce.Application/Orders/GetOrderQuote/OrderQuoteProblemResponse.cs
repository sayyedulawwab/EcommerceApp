namespace Ecommerce.Application.Orders.GetOrderQuote;

public sealed class OrderQuoteProblemResponse
{
    public required string Code { get; init; }
    // Null for a problem with the coupon.
    public Guid? ProductId { get; init; }
}

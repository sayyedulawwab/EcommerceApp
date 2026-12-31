namespace Ecommerce.Application.Orders.GetOrderQuote;

public sealed class OrderQuoteLineResponse
{
    public Guid ProductId { get; init; }
    // Null when there is no such product.
    public string? Name { get; init; }
    public int Quantity { get; init; }
    // Null, like LineTotal, when there is no such product or it isn't sold in the market.
    public decimal? UnitPrice { get; init; }
    public int? Stock { get; init; }
    public decimal? LineTotal { get; init; }
}

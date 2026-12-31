using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.GetOrderQuote;
public record OrderQuoteItem(Guid ProductId, int Quantity);
public record GetOrderQuoteQuery(string Market, List<OrderQuoteItem> Items, string? CouponCode = null) : IQuery<OrderQuoteResponse>;

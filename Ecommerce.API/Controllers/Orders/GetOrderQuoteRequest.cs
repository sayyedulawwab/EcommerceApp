namespace Ecommerce.API.Controllers.Orders;

public record GetOrderQuoteItemRequest(Guid ProductId, int Quantity);
public record GetOrderQuoteRequest(string Market, List<GetOrderQuoteItemRequest> Items, string? CouponCode = null);

using Ecommerce.Application.Abstractions.Messaging;

namespace Ecommerce.Application.Orders.PlaceOrder;
public record OrderStockItem(Guid ProductId, int Quantity);
public record OrderAddress(string FullName, string Phone, string Line1, string? Line2, string City, string? PostalCode, string Country)
{
    // Personal data: a record prints every property, so printing the command would show it.
    public override string ToString() => nameof(OrderAddress);
}
public record PlaceOrderCommand(
    Guid UserId,
    string Market,
    List<OrderStockItem> Items,
    string PaymentMethod,
    OrderAddress Address,
    decimal ExpectedTotal,
    // Made by the client once for each order it means to place, and sent again with every retry.
    Guid ClientOrderId,
    string? CouponCode = null) : ICommand<PlacedOrderResponse>;

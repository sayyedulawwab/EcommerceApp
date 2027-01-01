using System.Text.Json.Serialization;

namespace Ecommerce.API.Controllers.Orders;

public record PlaceOrderProductRequest(Guid ProductId, int Quantity);
public record PlaceOrderAddressRequest(
    string FullName,
    string Phone,
    string Line1,
    string City,
    string Country,
    string? Line2 = null,
    string? PostalCode = null)
{
    // Personal data: MVC logs an action's arguments at Trace, and a record prints every property.
    public override string ToString() => nameof(PlaceOrderAddressRequest);
}
public record PlaceOrderRequest(
    string Market,
    List<PlaceOrderProductRequest> Items,
    string PaymentMethod,
    PlaceOrderAddressRequest Address,
    // Without this a left-out total would read as 0.
    [property: JsonRequired] decimal ExpectedTotal,
    // Made by the client once for each order, and sent again with every retry. An empty one is refused.
    [property: JsonRequired] Guid ClientOrderId,
    string? CouponCode = null);
